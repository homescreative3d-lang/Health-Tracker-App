using HealthTracker.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Services;

/// <summary>Counts of reminder deliveries, for the health endpoint and logs (BE-13).</summary>
public static class ReminderStats
{
    /// <summary>Deliveries scheduled in the last hour, by status.</summary>
    /// <param name="db">Database context.</param>
    public static async Task<Dictionary<string, int>> LastHourAsync(AppDbContext db)
    {
        try
        {
            var since = DateTimeOffset.UtcNow.AddHours(-1);
            return (await db.NotificationDeliveries.Where(d => d.ScheduledFor >= since).Select(d => d.Status).ToListAsync())
                .GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        }
        catch (Exception)
        {
            return new Dictionary<string, int>();
        }
    }
}
