using HealthTracker.Api.Data;
using HealthTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Services;

/// <summary>Keeps "refill" notifications in step with the medicine's stock.</summary>
public static class RefillNotices
{
    /// <summary>
    /// Resolves the medicine's open refill reminders once its stock is back above the refill
    /// threshold (after a refill, an undone dose or a stock correction): they stay in the list,
    /// marked resolved and read, so the bell no longer asks for a refill that isn't needed.
    /// The caller saves the changes.
    /// </summary>
    /// <param name="db">Database context.</param>
    /// <param name="medicine">Medicine whose stock just changed.</param>
    public static async Task ResolveIfStockedAsync(AppDbContext db, Medicine medicine)
    {
        if (medicine.IsRecurring && medicine.SupplyCount <= medicine.RefillThreshold)
            return;
        var id = medicine.Id.ToString();
        var open = await db.Notifications.Where(n => n.Type == "refill_low" && n.ResolvedAt == null && n.DataJson.Contains(id)).ToListAsync();
        var unit = string.IsNullOrWhiteSpace(medicine.StockUnit) ? "doses" : medicine.StockUnit + "s";
        foreach (var n in open)
        {
            n.ResolvedAt = DateTimeOffset.UtcNow;
            n.ResolvedReason = $"Stock topped up: {medicine.StockQuantity:0.##} {unit} now";
            n.IsRead = true;
        }
    }
}
