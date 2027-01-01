using HealthTracker.Api.Data;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Controllers;

/// <summary>Body of <c>PUT /api/sync</c>.</summary>
/// <param name="Enabled">Keep data on the server too.</param>
public record CloudSyncRequest(bool Enabled);

/// <summary>Keeps the copy of a person's data on their phone in step with the server.</summary>
[Authorize]
[Route("api/sync")]
public class SyncController(AppDbContext db, IPatientAccessService access) : ApiControllerBase
{
    /// <summary>How far back the phone keeps doses.</summary>
    private const int DaysKept = 400;

    /// <summary>Whether this account syncs, and whether the person may change that.</summary>
    /// <response code="200">The state.</response>
    [HttpGet]
    [ProducesResponseType<CloudSyncState>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get() => Ok(await CloudSync.GetAsync(db, (await db.Users.FindAsync(CurrentUserId))!));

    /// <summary>Turns sync on or off. Refused for anyone in a family, a care team or a linked record.</summary>
    /// <response code="200">The new state.</response>
    /// <response code="409">This account shares its data, so sync stays on.</response>
    [HttpPut]
    [ProducesResponseType<CloudSyncState>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Put(CloudSyncRequest r)
    {
        var user = (await db.Users.FindAsync(CurrentUserId))!;
        var state = await CloudSync.GetAsync(db, user);
        if (!state.CanChange)
            return Conflict(new { message = "Other people use this data, so it stays in sync.", code = "conflict" });
        user.CloudSync = r.Enabled;
        await db.SaveChangesAsync();
        return Ok(state with { Enabled = r.Enabled });
    }

    /// <summary>
    /// Everything the phone needs to work without a connection: the medicines, doses, stock movements
    /// and change history of every person this account can see.
    /// </summary>
    /// <response code="200">Raw rows, one list for each kind.</response>
    [HttpGet("snapshot")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Snapshot()
    {
        var ids = await access.GetAccessiblePatientIdsAsync(CurrentUserId);
        var from = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-DaysKept);
        var since = DateTimeOffset.UtcNow.AddDays(-DaysKept);
        var people = await db.Patients.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Join(db.Users, p => p.UserId, u => u.Id, (p, u) => new { p.Id, u.TimeZoneId }).ToListAsync();
        var doses = await db.DoseEvents.AsNoTracking().Where(d => ids.Contains(d.PatientId) && d.Date >= from).ToListAsync();
        var actors = doses.Where(d => d.ActionedByUserId.HasValue).Select(d => d.ActionedByUserId!.Value).Distinct().ToList();
        return Ok(new
        {
            at = DateTimeOffset.UtcNow,
            zones = people.ToDictionary(p => p.Id, p => p.TimeZoneId),
            names = await db.Users.Where(u => actors.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName),
            medicines = await db.Medicines.AsNoTracking().Where(m => ids.Contains(m.PatientId)).ToListAsync(),
            doses,
            refills = await db.RefillLogs.AsNoTracking().Where(r => ids.Contains(r.PatientId)).ToListAsync(),
            changes = await db.AuditLogs.AsNoTracking().Where(a => a.PatientId != null && ids.Contains(a.PatientId.Value) && a.At >= since)
                .OrderByDescending(a => a.At).Take(2000).Select(a => new { a.Id, a.EntityType, a.EntityId, a.MedicineId, a.PatientId, a.Action, a.ActorName, a.Reason, a.Summary, a.At }).ToListAsync()
        });
    }
}
