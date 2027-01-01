using System.Security.Cryptography;
using HealthTracker.Api.Contracts;
using HealthTracker.Api.Data;
using HealthTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Services;

/// <summary>A sign-in step that can't go on, with the status, stable code and words to send back.</summary>
public sealed class SignInException(int status, string code, string message) : Exception(message)
{
    /// <summary>HTTP status.</summary>
    public int Status { get; } = status;
    /// <summary>Stable error code.</summary>
    public string Code { get; } = code;
}

/// <summary>Sends and checks the codes that prove someone owns an email address.</summary>
public interface IEmailCodes
{
    /// <summary>Whether codes can be delivered.</summary>
    bool CanSend { get; }

    /// <summary>Stores <paramref name="pending"/> and emails its code.</summary>
    /// <exception cref="SignInException">Too many codes, or email isn't working.</exception>
    Task<EmailCodeSentResponse> SendAsync(EmailCode pending, CancellationToken ct = default);

    /// <summary>Emails a new code for the same request; the previous code stops working.</summary>
    /// <exception cref="SignInException">Unknown or finished request, or asked again too soon.</exception>
    Task<EmailCodeSentResponse> ResendAsync(Guid id, CancellationToken ct = default);

    /// <summary>Checks a code and uses it up. The caller saves what it was for.</summary>
    /// <exception cref="SignInException">Wrong, expired or already used.</exception>
    Task<EmailCode> RedeemAsync(Guid id, string code, CancellationToken ct = default);
}

/// <summary>EF Core and SMTP implementation of <see cref="IEmailCodes"/>.</summary>
public sealed class EmailCodes(AppDbContext db, IEmailSender email, IWebHostEnvironment env, ILogger<EmailCodes> log) : IEmailCodes
{
    /// <summary>How long a code works.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    /// <summary>Wait between two codes for the same request.</summary>
    public static readonly TimeSpan ResendAfter = TimeSpan.FromSeconds(60);
    const int MaxAttempts = 5;
    const int MaxSends = 5;
    const int MaxRequestsPerHour = 5;

    /// <inheritdoc />
    public bool CanSend => email.IsConfigured || env.IsDevelopment();

    /// <inheritdoc />
    public async Task<EmailCodeSentResponse> SendAsync(EmailCode pending, CancellationToken ct = default)
    {
        if (!CanSend)
            throw Unavailable();
        var now = DateTimeOffset.UtcNow;
        // Unfinished sign-ups hold a name and phone number, so they aren't kept.
        db.EmailCodes.RemoveRange(await db.EmailCodes.Where(c => c.CreatedAt < now.AddDays(-1)).ToListAsync(ct));
        if (await db.EmailCodes.CountAsync(c => c.Email == pending.Email && c.CreatedAt > now.AddHours(-1), ct) >= MaxRequestsPerHour)
            throw new SignInException(StatusCodes.Status429TooManyRequests, "too_many_codes", "Too many codes were sent to this email. Try again in an hour.");
        db.EmailCodes.Add(pending);
        return await DeliverAsync(pending, ct);
    }

    /// <inheritdoc />
    public async Task<EmailCodeSentResponse> ResendAsync(Guid id, CancellationToken ct = default)
    {
        var c = await db.EmailCodes.FindAsync([id], ct);
        if (c is null || c.Attempts >= MaxAttempts || c.Sends >= MaxSends)
            throw Ended();
        if (DateTimeOffset.UtcNow < c.SentAt + ResendAfter)
            throw new SignInException(StatusCodes.Status429TooManyRequests, "too_many_codes", "We just sent a code. Wait a minute before asking for another.");
        return await DeliverAsync(c, ct);
    }

    /// <inheritdoc />
    public async Task<EmailCode> RedeemAsync(Guid id, string code, CancellationToken ct = default)
    {
        var c = await db.EmailCodes.FindAsync([id], ct);
        if (c is null || c.Attempts >= MaxAttempts)
            throw Ended();
        if (c.ExpiresAt < DateTimeOffset.UtcNow)
            throw new SignInException(StatusCodes.Status400BadRequest, "code_expired", "This code has expired. Ask for a new one.");
        // Count the guess before looking at it, so guesses sent at the same moment can't share one count.
        c.Attempts++;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Wrong();
        }
        if (!SetupCodes.Verify(c.CodeHash, code))
            throw c.Attempts >= MaxAttempts ? Ended() : Wrong();

        db.EmailCodes.Remove(c);
        return c;
    }

    private async Task<EmailCodeSentResponse> DeliverAsync(EmailCode c, CancellationToken ct)
    {
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        c.CodeHash = SetupCodes.Hash(code);
        c.SentAt = DateTimeOffset.UtcNow;
        c.ExpiresAt = c.SentAt + Lifetime;
        c.Sends++;
        await db.SaveChangesAsync(ct);
        var sent = await email.SendAsync(c.Email, $"{code} is your Tended code",
            $"Your Tended code is {code}\n\nEnter it in the app within {Lifetime.TotalMinutes:0} minutes.\n\nDidn't ask for this? Ignore this email. Never share the code with anyone.", null, ct);
        if (!sent && env.IsDevelopment())
            log.LogWarning("SMTP not configured; development email code: {Code}", code);
        else if (!sent)
            throw Unavailable();
        return new EmailCodeSentResponse(c.Id, c.Email, (int)Lifetime.TotalMinutes);
    }

    private static SignInException Wrong() => new(StatusCodes.Status400BadRequest, "code_wrong", "That code isn't right. Check the email and try again.");

    private static SignInException Ended() => new(StatusCodes.Status400BadRequest, "code_ended", "This code can't be used any more. Go back and start again.");

    private static SignInException Unavailable() => new(StatusCodes.Status503ServiceUnavailable, "email_unavailable", "We can't send email right now. Try again later, or continue with Google.");
}
