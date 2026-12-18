using HealthTracker.Api.Data;
using HealthTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Services;

/// <summary>Keeps "refill" notifications in step with the medicine's stock.</summary>
public static class RefillNotices
{
    /// <summary>
    /// Removes the medicine's refill reminders once its stock is back above the refill threshold
    /// (after a refill, an undone dose or a stock correction), so the bell no longer asks for a
    /// refill that isn't needed. The caller saves the changes.
    /// </summary>
    /// <param name="db">Database context.</param>
    /// <param name="medicine">Medicine whose stock just changed.</param>
    public static async Task ResolveIfStockedAsync(AppDbContext db, Medicine medicine)
    {
        if (medicine.IsRecurring && medicine.SupplyCount <= medicine.RefillThreshold)
            return;
        var id = medicine.Id.ToString();
        var stale = await db.Notifications.Where(n => n.Type == "refill_low" && n.DataJson.Contains(id)).ToListAsync();
        db.Notifications.RemoveRange(stale);
    }
}

