using System.Text.Json;
using HealthTracker.Api.Domain;
using HealthTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Data;

/// <summary>
/// One-time, idempotent merge of old-style reschedules into versioned schedules (BE-03).
/// </summary>
/// <remarks>
/// Before schedules were versioned, a reschedule ended the medicine (<c>EndedOn</c>) and copied it
/// into a new row (<c>RescheduledFromId</c>), splitting stock and showing two cards until the
/// change took effect. For every such chain this keeps the newest row, turns each older row into a
/// closed schedule version on it, moves doses, audit entries and stock entries over, removes the
/// stock the older row used after the copy was made, and deletes the older rows.
/// Runs on every start-up but only does work while legacy copies exist.
/// </remarks>
public static class ScheduleVersionMigration
{
    /// <summary>Merges all legacy reschedule chains.</summary>
    /// <param name="db">Database context.</param>
    /// <param name="log">Optional logger.</param>
    /// <returns>The number of chains merged.</returns>
    public static async Task<int> RunAsync(AppDbContext db, ILogger? log = null)
    {
        if (!await db.Medicines.AnyAsync(m => m.RescheduledFromId != null))
            return 0;
        var linked = await db.Medicines.Where(m => m.RescheduledFromId != null).ToListAsync();
        var merged = 0;
        // Chain ends: copies nothing else was copied from.
        var parents = linked.Select(m => m.RescheduledFromId!.Value).ToHashSet();
        foreach (var leaf in linked.Where(m => !parents.Contains(m.Id)).ToList())
        {
            try
            {
                await MergeChainAsync(db, leaf);
                await db.SaveChangesAsync();
                merged++;
            }
            catch (Exception ex)
            {
                db.ChangeTracker.Clear();
                log?.LogError(ex, "Could not merge rescheduled copies into medicine {MedicineId}", leaf.Id);
            }
        }
        if (merged > 0)
            log?.LogInformation("Merged {Count} rescheduled medicines into versioned schedules", merged);
        return merged;
    }

    /// <summary>Folds the rows a medicine was copied from into it.</summary>
    static async Task MergeChainAsync(AppDbContext db, Medicine leaf)
    {
        // Oldest first: root ... leaf.
        var chain = new List<Medicine> { leaf };
        var seen = new HashSet<Guid> { leaf.Id };
        while (chain[0].RescheduledFromId is Guid prevId && seen.Add(prevId))
        {
            var prev = await db.Medicines.FindAsync(prevId);
            if (prev is null)
                break;
            chain.Insert(0, prev);
        }
        var older = chain.Take(chain.Count - 1).ToList();
        var root = chain[0];
        var olderIds = older.Select(m => m.Id).ToList();

        // Closed versions from the older rows: each ran from its own start (or its own
        // ScheduleValidFrom) until the day the next copy took over.
        var versions = new List<ScheduleVersion>();
        for (var i = 0; i < older.Count; i++)
        {
            var row = older[i];
            var next = chain[i + 1];
            versions.AddRange(ScheduleVersions.Past(row));
            var current = ScheduleVersions.Current(row);
            var validTo = row.EndedOn ?? next.StartDate;
            if (validTo > current.ValidFrom)
                versions.Add(current with { ValidTo = validTo });
        }
        var leafCurrentFrom = leaf.ScheduleValidFrom ?? leaf.StartDate;
        versions.AddRange(ScheduleVersions.Past(leaf));

        // The leaf takes the course start and length of the original medicine.
        var leafStart = leaf.StartDate;
        leaf.StartDate = root.StartDate;
        leaf.DurationType = root.DurationType;
        leaf.DurationValue = root.DurationValue;
        leaf.DurationUnit = root.DurationUnit;
        leaf.ScheduleValidFrom = leafCurrentFrom == leaf.StartDate ? null : leafCurrentFrom;
        if (leaf.FirstDoseTime is not null && leafCurrentFrom != leafStart)
            leaf.FirstDoseTime = null;
        ScheduleVersions.SetPast(leaf, versions.Where(v => v.ValidFrom < leafCurrentFrom).Select(v =>
            v.ValidTo is { } to && to > leafCurrentFrom ? v with { ValidTo = leafCurrentFrom } : v));
        leaf.RescheduledFromId = null;
        leaf.EndedOn = null;

        // Stock: the copy started with the old row's stock; doses taken on the old rows after the
        // copy was made reduced only the old row, so take them off the one remaining stock.
        var copiedAt = await db.AuditLogs
            .Where(a => a.EntityId == leaf.Id && (a.Action == "schedule_changed" || a.Action == "rescheduled"))
            .OrderBy(a => a.At).Select(a => (DateTimeOffset?)a.At).FirstOrDefaultAsync();
        if (copiedAt is not null)
        {
            var (perDose, _) = DoseQuantity.Parse(leaf.DoseAmount, leaf.Form);
            var takenAfter = await db.DoseEvents.CountAsync(e => olderIds.Contains(e.MedicineId) && e.Status == "taken" && e.TakenAt > copiedAt);
            if (takenAfter > 0)
            {
                leaf.StockQuantity = Math.Max(0, leaf.StockQuantity - takenAfter * perDose);
                StockPlanner.SyncDoses(leaf);
            }
        }

        // Doses: move to the remaining medicine; where both rows have the same slot, keep the
        // recorded one (or the remaining medicine's own). Clashing rows are deleted first so the
        // unique (patient, medicine, date, time) index never sees two rows for one slot.
        var leafSlots = (await db.DoseEvents.Where(e => e.MedicineId == leaf.Id).ToListAsync())
            .GroupBy(e => (e.Date, e.Time)).ToDictionary(g => g.Key, g => g.First());
        var moving = new List<DoseEvent>();
        foreach (var e in await db.DoseEvents.Where(e => olderIds.Contains(e.MedicineId)).OrderBy(e => e.Date).ToListAsync())
        {
            if (leafSlots.TryGetValue((e.Date, e.Time), out var clash))
            {
                var keepOld = e.Status is not ("pending" or "missed") && clash.Status is "pending" or "missed";
                if (!keepOld)
                {
                    db.DoseEvents.Remove(e);
                    continue;
                }
                db.DoseEvents.Remove(clash);
                moving.Remove(clash);
            }
            moving.Add(e);
            leafSlots[(e.Date, e.Time)] = e;
        }
        await db.SaveChangesAsync();
        foreach (var e in moving.Where(e => e.MedicineId != leaf.Id))
            e.MedicineId = leaf.Id;
        if (db.Database.IsNpgsql())
        {
            // Reminder jobs of the Go worker for the old rows are rebuilt from the merged medicine.
            foreach (var oldId in olderIds)
                await db.Database.ExecuteSqlRawAsync("""
                    DO $$ BEGIN
                      IF to_regclass('"NotificationJobs"') IS NOT NULL THEN
                        DELETE FROM "NotificationJobs" WHERE "MedicineId" = {0}::uuid AND "Status" = 'pending';
                      END IF;
                    END $$;
                    """.Replace("{0}", $"'{oldId}'"));
        }

        foreach (var a in await db.AuditLogs.Where(a => (a.MedicineId != null && olderIds.Contains(a.MedicineId.Value)) || olderIds.Contains(a.EntityId)).ToListAsync())
        {
            if (a.MedicineId is Guid mid && olderIds.Contains(mid))
                a.MedicineId = leaf.Id;
            if (a.EntityType == "medicine" && olderIds.Contains(a.EntityId))
                a.EntityId = leaf.Id;
        }
        foreach (var r in await db.RefillLogs.Where(r => olderIds.Contains(r.MedicineId)).ToListAsync())
            r.MedicineId = leaf.Id;
        db.Medicines.RemoveRange(older);
    }
}
