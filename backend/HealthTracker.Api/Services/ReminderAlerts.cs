using HealthTracker.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Services;

/// <summary>
/// Alerts the team when reminders are failing (BE-13): at most every 10 minutes it counts the
/// last hour's reminder deliveries; when 5 or more failed (or none of many were sent) it logs a
/// warning and, if <c>Ops:AlertEmail</c> is set, emails it, at most once every 6 hours.
/// </summary>
public static class ReminderAlerts
{
    static DateTimeOffset lastCheck = DateTimeOffset.MinValue;
    static DateTimeOffset lastAlert = DateTimeOffset.MinValue;

    /// <summary>Failed deliveries in an hour that raise an alert.</summary>
    public const int FailureThreshold = 5;

    /// <summary>Runs the check when it's due.</summary>
    public static async Task CheckAsync(IServiceProvider services, ILogger log, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (now - lastCheck < TimeSpan.FromMinutes(10))
            return;
        lastCheck = now;
        var db = services.GetRequiredService<AppDbContext>();
        var since = now.AddHours(-1);
        var statuses = await db.NotificationDeliveries.Where(d => d.ScheduledFor >= since).Select(d => d.Status).ToListAsync(ct);
        var failed = statuses.Count(s => s == "failed");
        var sent = statuses.Count(s => s == "sent");
        if (failed < FailureThreshold && !(statuses.Count >= 10 && sent == 0))
            return;
        var summary = $"Reminder deliveries in the last hour: {statuses.Count} total, {sent} sent, {failed} failed.";
        log.LogWarning("REMINDER ALERT: {Summary}", summary);
        if (now - lastAlert < TimeSpan.FromHours(6))
            return;
        lastAlert = now;
        var to = services.GetRequiredService<IConfiguration>()["Ops:AlertEmail"];
        if (!string.IsNullOrWhiteSpace(to))
            await services.GetRequiredService<IEmailSender>().SendAsync(to, "Tended: reminders are failing",
                $"{summary}\n\nCheck /api/health (scheduler.lastError) and the push configuration.", null, ct);
    }
}
