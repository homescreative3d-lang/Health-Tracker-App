using System.Globalization;
using System.Security.Claims;
using HealthTracker.Api.Data;
using HealthTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Infrastructure;

/// <summary>
/// Accepts changes from a phone that may send the same one twice. A phone that loses its connection
/// can't know whether the last change arrived, so each carries an id (<c>X-Tended-Op</c>). The change
/// and its id are saved in one transaction: a repeat gets the first answer and changes nothing, so a
/// refill is never counted twice.
/// </summary>
public sealed class SyncedRequests(RequestDelegate next)
{
    /// <summary>Header set on the answer when someone else had recorded something different.</summary>
    public const string ConflictHeader = "X-Tended-Conflict";

    /// <summary>How long a phone may stay offline (or unsynced) and still send its changes.</summary>
    private static readonly TimeSpan Oldest = TimeSpan.FromDays(400);

    /// <summary>Runs the request, or replays its stored answer.</summary>
    public async Task InvokeAsync(HttpContext http, AppDbContext db)
    {
        var headers = http.Request.Headers;
        if (HttpMethods.IsGet(http.Request.Method)
            || !Guid.TryParse(headers["X-Tended-Op"], out var opId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await next(http);
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (!DateTimeOffset.TryParse(headers["X-Tended-At"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            || at < now - Oldest)
        {
            http.Response.StatusCode = StatusCodes.Status400BadRequest;
            await http.Response.WriteAsJsonAsync(new { message = "This change is too old to add.", code = "validation_error" });
            return;
        }

        // A phone with a fast clock must not record the future.
        Clock.Synced = new Clock.SyncedChange(
            (at > now ? now : at).ToUniversalTime(),
            Guid.TryParse(headers["X-Tended-Id"], out var id) ? id : null,
            headers["X-Tended-Base"].FirstOrDefault(),
            headers["X-Tended-Slot"].FirstOrDefault());

        var body = http.Response.Body;
        using var answer = new MemoryStream();
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            // Two copies arriving together: the second waits for the first to finish.
            if (db.Database.IsNpgsql())
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({opId.ToString()}, 0))", http.RequestAborted);
            var done = await db.SyncedOperations.AsNoTracking().FirstOrDefaultAsync(o => o.UserId == userId && o.Id == opId);
            if (done is not null)
            {
                http.Response.StatusCode = done.Status;
                if (done.Conflict)
                    http.Response.Headers[ConflictHeader] = "1";
                if (done.Response.Length > 0)
                {
                    http.Response.ContentType = "application/json; charset=utf-8";
                    await http.Response.WriteAsync(done.Response);
                }

                return;
            }

            http.Response.Body = answer;
            await next(http);

            var conflict = Clock.Synced.Conflict;
            if (http.Response.StatusCode < 400)
            {
                db.SyncedOperations.Add(new SyncedOperation
                {
                    Id = opId,
                    UserId = userId,
                    Status = http.Response.StatusCode,
                    Conflict = conflict,
                    Response = System.Text.Encoding.UTF8.GetString(answer.ToArray())
                });
                await db.SaveChangesAsync();
                if (transaction is not null)
                    await transaction.CommitAsync();
            }

            if (conflict)
                http.Response.Headers[ConflictHeader] = "1";
            http.Response.Body = body;
            answer.Position = 0;
            await answer.CopyToAsync(body);
        }
        finally
        {
            http.Response.Body = body;
            Clock.Synced = null;
        }
    }
}
