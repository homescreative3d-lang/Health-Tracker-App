using HealthTracker.Api.Domain;
using HealthTracker.Api.Data;
using HealthTracker.Api.Infrastructure;
using HealthTracker.Api.Services;
using Microsoft.EntityFrameworkCore;

// Composition root: registers services, configures the HTTP pipeline and starts the API.
var builder = WebApplication.CreateBuilder(args);
DoseSchedule.EarlyActionMinutes = Math.Clamp(builder.Configuration.GetValue("Doses:EarlyActionMinutes", 30), 0, 120);

builder.Services.AddControllers(o => o.Filters.Add<AccessGuard>());
builder.Services.AddMemoryCache();
builder.Services.AddSwaggerDocumentation();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// One shared connection pool + pooled DbContexts (see DatabaseRegistration).
builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddApplicationServices();

builder.Services.AddJwtAuthentication(builder.Configuration);
// Sign-in, setup-code and password-reset requests: at most 20 a minute per IP address;
// support messages: 5 a minute. Excess requests get 429 with a friendly message.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, ct) =>
        await ctx.HttpContext.Response.WriteAsJsonAsync(new { message = "Too many attempts. Wait a minute and try again.", code = "rate_limited" }, ct);
    // Render's proxy puts the caller's address first in X-Forwarded-For.
    static string Client(HttpContext http) =>
        http.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim() is { Length: > 0 } ip
            ? ip
            : http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    o.AddPolicy("auth", http => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        Client(http),
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("support", http => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        Client(http),
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddAuthorization();
builder.Services.AddCors(options => options.AddPolicy("web", policy => policy
    .WithOrigins(
        (builder.Configuration["Frontend:Url"] ?? "https://healthsteady.netlify.app").TrimEnd('/'),
        (builder.Configuration["Frontend:LocalUrl"] ?? "http://localhost:5173").TrimEnd('/'),
        // Capacitor Android WebView origin. Without this, API calls from the native shell
        // are blocked by the browser CORS layer even though the API is reachable.
        "https://localhost",
        "http://localhost")
    .AllowAnyHeader()
    .WithExposedHeaders(SyncedRequests.ConflictHeader)
    .AllowAnyMethod()
    .AllowCredentials()));

var app = builder.Build();

if (!app.Environment.IsEnvironment("Testing") && !app.Environment.IsDevelopment()
    && !app.Services.GetRequiredService<INeonObjectStorage>().IsConfigured)
    throw new InvalidOperationException(
        "Neon Object Storage is required. Configure AWS_ENDPOINT_URL_S3, AWS_ACCESS_KEY_ID and AWS_SECRET_ACCESS_KEY.");

await DatabaseInitializer.InitializeAsync(app.Services);
// Push works without manual setup: load configured keys or generate and persist a pair once.
await VapidKeyStore.InitializeAsync(app.Services);
await IFeatureFlags.SeedAsync(app.Services);
await FileLinks.InitializeAsync(app.Services);

app.UseExceptionHandler();
app.UseSwaggerDocumentation();
app.UseCors("web");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<SyncedRequests>();
app.MapControllers();
app.MapGet("/api/health", async (AppDbContext db, INeonObjectStorage storage) =>
    await db.Database.CanConnectAsync()
        ? Results.Ok(new
        {
            // Reminder deliveries in the last hour across all users (BE-13): a rising "failed"
            // count, or nothing "sent" while doses are due, means reminders aren't reaching people.
            reminders = await ReminderStats.LastHourAsync(db),
            status = "ok",
            database = "connected",
            storage = storage.IsConfigured ? "configured" : "missing",
            // Reminder scheduler status, to diagnose missing dose reminders without server logs.
            scheduler = new
            {
                provider = NotificationScheduler.LastProvider,
                lastRunAt = NotificationScheduler.LastRunAt,
                lastRunSeconds = NotificationScheduler.LastRunDuration?.TotalSeconds,
                lastRunErrors = NotificationScheduler.LastRunErrors,
                lastError = NotificationScheduler.LastError
            }
        })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable))
    .WithName("Health")
    .WithTags("Health")
    .WithSummary("Liveness/readiness probe used by Render: checks database connectivity and storage configuration.");

app.Run();

/// <summary>Entry point; partial so integration tests can reference it via WebApplicationFactory.</summary>
public partial class Program;
