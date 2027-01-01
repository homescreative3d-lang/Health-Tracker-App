using HealthTracker.Api.Data;
using HealthTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Services;

/// <summary>Whether an account's data is kept on the server as well as on the phone.</summary>
/// <param name="Enabled">Changes are sent to the server.</param>
/// <param name="CanChange">The person may switch it in the app.</param>
/// <param name="Reason">Why it can't be switched: <c>family</c>, <c>shared</c> or <c>server</c>.</param>
public record CloudSyncState(bool Enabled, bool CanChange, string? Reason);

/// <summary>
/// Rules for keeping data on the server. It is on for everyone by default. Only someone who uses Tended
/// alone may turn it off, because a family or care team can't see doses that stay on one phone.
/// </summary>
public static class CloudSync
{
    /// <summary>Server setting: <c>false</c> keeps every account that isn't shared on its own phone.</summary>
    public const string SettingKey = "sync.enabled";

    /// <summary>Works out the state, and turns sync back on when the account became shared.</summary>
    public static async Task<CloudSyncState> GetAsync(AppDbContext db, AppUser user)
    {
        var family = await db.FamilyMembers.AnyAsync(m => m.UserId == user.Id && m.Status == "approved");
        var shared = family
            || await db.OrgMembers.AnyAsync(m => m.UserId == user.Id && m.Status == "active")
            || await db.Patients.AnyAsync(p => p.LinkedUserId == user.Id || (p.UserId == user.Id && p.LinkedUserId != null));
        if (shared)
        {
            if (!user.CloudSync)
            {
                user.CloudSync = true;
                await db.SaveChangesAsync();
            }

            return new CloudSyncState(true, false, family ? "family" : "shared");
        }

        var setting = await db.ServerSettings.Where(s => s.Key == SettingKey).Select(s => s.Value).FirstOrDefaultAsync();
        return string.Equals(setting, "false", StringComparison.OrdinalIgnoreCase)
            ? new CloudSyncState(false, false, "server")
            : new CloudSyncState(user.CloudSync, true, null);
    }
}
