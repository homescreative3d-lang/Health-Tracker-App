using HealthTracker.Api.Infrastructure;
using HealthTracker.Api.Contracts;
using System.Text.Json;
using HealthTracker.Api.Data;
using HealthTracker.Api.Domain;
using HealthTracker.Api.Models;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Controllers;

/// <summary>
/// Pausing, resuming and rescheduling a medicine's schedule.
/// </summary>
[Authorize]
[Route("api/medicine-actions")]
public class MedicineActionsController(AppDbContext db, IPatientAccessService access, ICareTeamNotifier notifier, IAuditTrail audit) : ApiControllerBase
{
    /// <summary>
    /// Pauses a medicine from a start date, optionally until an end date (inclusive).
    /// </summary>
    /// <param name="id">Medicine id.</param>
    /// <param name="request">Dates in <c>YYYY-MM-DD</c> (omit <c>endDate</c> to pause until resumed) and a required reason (audited).</param>
    /// <response code="200">The new pause range.</response>
    /// <response code="400">A date is invalid or the end is before the start (previously a malformed end date returned 500).</response>
    /// <response code="403">No access to the medicine's patient.</response>
    /// <response code="404">Medicine not found.</response>
    [HttpPost("{id:guid}/pause")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Pause(Guid id, PauseMedicineRequest request)
    {
        var medicine = await db.Medicines.FindAsync(id);
        if (medicine is null)
            return NotFound();
        if (!await access.CanAccessPatientAsync(CurrentUserId, medicine.PatientId))
            return Forbid();
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 3)
            return BadRequestMessage("Tell us briefly why this medicine is being paused.");
        if (!DateOnly.TryParse(request.StartDate, out var start))
            return BadRequestMessage("Invalid pause date.");
        DateOnly? end = null;
        if (!string.IsNullOrWhiteSpace(request.EndDate))
        {
            if (!DateOnly.TryParse(request.EndDate, out var parsedEnd) || parsedEnd < start)
                return BadRequestMessage("The pause end date must be a valid date on or after the start date.");
            end = parsedEnd;
        }

        medicine.PauseStartDate = start;
        medicine.PauseEndDate = end;
        await audit.RecordAsync(CurrentUserId, "medicine", medicine.Id, "paused",
            $"{medicine.Name} paused from {start:ddd d MMM}{(end.HasValue ? $" to {end:ddd d MMM}" : " until resumed")}",
            medicine.PatientId, medicine.Id, request.Reason, new { start = start.ToString("yyyy-MM-dd"), end = end?.ToString("yyyy-MM-dd") });
        await db.SaveChangesAsync();
        return Ok(new { medicine.Id, medicine.PauseStartDate, medicine.PauseEndDate });
    }

    /// <summary>
    /// Ends a pause as of today (UTC); doses resume tomorrow.
    /// </summary>
    /// <param name="id">Medicine id.</param>
    /// <response code="200">The updated pause range.</response>
    /// <response code="403">No access to the medicine's patient.</response>
    /// <response code="404">Medicine not found.</response>
    [HttpPost("{id:guid}/resume")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Resume(Guid id)
    {
        var medicine = await db.Medicines.FindAsync(id);
        if (medicine is null)
            return NotFound();
        if (!await access.CanAccessPatientAsync(CurrentUserId, medicine.PatientId))
            return Forbid();
        // BUG-01: the pause end date is inclusive, so ending it "today" kept today paused (the
        // medicine looked resumed in the toast/log but stayed paused). Resume from today instead:
        // a pause that began today or later is removed; an older pause ends yesterday.
        var patient = await db.Patients.FindAsync(medicine.PatientId);
        var owner = patient is null ? null : await db.Users.FindAsync(patient.UserId);
        var today = DoseSchedule.LocalToday(DoseSchedule.ResolveTimeZone(owner?.TimeZoneId));
        if (!DoseSchedule.IsPaused(medicine, today) && !(medicine.PauseStartDate > today))
            return BadRequestMessage($"{medicine.Name} isn't paused.");
        if (medicine.PauseStartDate >= today)
        {
            medicine.PauseStartDate = null;
            medicine.PauseEndDate = null;
        }
        else
        {
            medicine.PauseEndDate = today.AddDays(-1);
        }

        await audit.RecordAsync(CurrentUserId, "medicine", medicine.Id, "resumed", $"{medicine.Name} resumed", medicine.PatientId, medicine.Id);
        await db.SaveChangesAsync();
        return Ok(new { medicine.Id, medicine.PauseStartDate, medicine.PauseEndDate });
    }

    /// <summary>
    /// Changes a medicine's dose times from a date onwards, keeping earlier history intact.
    /// </summary>
    /// <remarks>
    /// The current record stops on <c>effectiveDate</c> (<c>endedOn</c>) and a new record continues
    /// with the new times, carrying the remaining supply and settings. The new record has
    /// <c>rescheduledFromId</c> and <c>previousTimes</c> so the app can mark it "Rescheduled".
    /// Doses already recorded on or after the date stay in history. The care team is notified.
    /// </remarks>
    /// <param name="id">Medicine id.</param>
    /// <param name="request">Effective date (today or later) and the new list of <c>HH:mm</c> times.</param>
    /// <response code="200">The new medicine record.</response>
    /// <response code="400">Invalid date/times, or the medicine is already rescheduled.</response>
    /// <response code="403">No access to the medicine's patient.</response>
    /// <response code="404">Medicine not found.</response>
    [HttpPost("{id:guid}/reschedule")]
    [RequiresFeature("rescheduling")]
    [ProducesResponseType<MedicineResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reschedule(Guid id, RescheduleMedicineRequest request)
    {
        var medicine = await db.Medicines.FindAsync(id);
        if (medicine is null)
            return NotFound();
        var patient = await db.Patients.FindAsync(medicine.PatientId);
        if (patient is null || !await access.CanAccessPatientAsync(CurrentUserId, medicine.PatientId))
            return Forbid();
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 3)
            return BadRequestMessage("Add a short reason for changing the schedule.");
        if (!DateOnly.TryParse(request.EffectiveDate, out var effective))
            return BadRequestMessage("Choose a valid start date for the new schedule.");
        var owner = await db.Users.FindAsync(patient.UserId);
        var zone = DoseSchedule.ResolveTimeZone(owner?.TimeZoneId);
        var today = DoseSchedule.LocalToday(zone);
        if (medicine.EndedOn.HasValue && medicine.EndedOn <= today)
            return BadRequestMessage($"{medicine.Name} has ended, so its schedule can't be changed.");
        if (effective < today)
            return BadRequestMessage("The new schedule can't start in the past.");
        var times = (request.Times ?? []).Select(t => t.Trim()).Where(t => t.Length > 0).Distinct().OrderBy(t => t).ToList();
        if (times.Count == 0 || times.Any(t => !TimeOnly.TryParseExact(t, "HH:mm", out _)))
            return BadRequestMessage("Add at least one valid dose time (HH:mm).");

        // Start on the first day (on/after the effective date) the medicine runs, so every-other-day
        // and cycle patterns stay aligned and nothing applies retroactively.
        var start = effective < medicine.StartDate ? medicine.StartDate : effective;
        var guard = 0;
        while (!DoseSchedule.Occurs(medicine, start) && guard++ < 400)
            start = start.AddDays(1);
        if (guard >= 400)
            return BadRequestMessage("This medicine has no upcoming doses to reschedule.");
        var timesThen = DoseSchedule.Times(ScheduleVersionsView(medicine, start)).ToList();
        if (times.SequenceEqual(timesThen))
            return BadRequestMessage("Nothing has changed. Pick a different start date or dose time.");

        // A change that takes effect today must never leave two doses for the same day:
        // - if a dose under the old times was already taken or skipped today, or none of the new
        //   times is still ahead today, today stays as it was and the new times start on the next day;
        // - otherwise today's still-open doses under the old times are replaced by the new times
        //   (new times that have already passed today are left out).
        var nowLocal = DoseSchedule.LocalTimeNow(zone);
        string? firstDoseTime = null;
        if (start == today)
        {
            var todays = await db.DoseEvents.Where(e => e.MedicineId == medicine.Id && e.Date == today).ToListAsync();
            var recordedToday = todays.Any(e => e.Status is "taken" or "skipped");
            var newTimeAheadToday = times.Any(t => string.CompareOrdinal(t, nowLocal) > 0);
            if (recordedToday || !newTimeAheadToday)
            {
                start = today.AddDays(1);
                guard = 0;
                while (!DoseSchedule.Occurs(medicine, start) && guard++ < 400)
                    start = start.AddDays(1);
                if (guard >= 400)
                    return BadRequestMessage("Today's dose is already recorded and this medicine has no later doses to reschedule.");
            }
            else
            {
                firstDoseTime = nowLocal;
                // Open doses under the old times are replaced (moves to another day stay recorded).
                db.DoseEvents.RemoveRange(todays.Where(e => e.Status is "pending" or "missed"));
            }
        }
        if (medicine.DurationType != "ongoing" && start.DayNumber >= medicine.StartDate.DayNumber + DoseSchedule.DurationInDays(medicine))
            return BadRequestMessage($"{medicine.Name}'s course ends before then, so there are no later doses to reschedule.");

        // Untouched doses already created for days the new schedule covers are dropped and
        // regenerated from it (recorded ones and doses moved in from other days stay).
        var stale = await db.DoseEvents
            .Where(e => e.MedicineId == medicine.Id && e.Date >= start && e.Date > today && e.Status == "pending" && e.RescheduledFromId == null)
            .ToListAsync();
        db.DoseEvents.RemoveRange(stale);

        var oldTimes = DoseSchedule.Times(medicine).ToList();
        ApplyNewVersion(medicine, start, times, firstDoseTime, request.Reason.Trim());

        string Fmt(IEnumerable<string> ts) => string.Join(", ", ts.Select(t => TimeOnly.ParseExact(t, "HH:mm").ToString("h:mm tt")));
        await audit.RecordAsync(CurrentUserId, "medicine", medicine.Id, "schedule_changed",
            $"{medicine.Name}: times changed from {Fmt(timesThen)} to {Fmt(times)} starting {start:ddd d MMM}",
            medicine.PatientId, medicine.Id, request.Reason, new { oldTimes = timesThen, times, effectiveDate = start.ToString("yyyy-MM-dd") });
        await db.SaveChangesAsync();

        await notifier.NotifyAsync(patient, "schedule_changed", "Medicine schedule changed",
            $"{medicine.Name} for {patient.Name} now runs at {Fmt(times)} from {start:ddd d MMM}.",
            new { medicineId = medicine.Id, patientId = patient.Id, patientName = patient.Name, medicineName = medicine.Name, effectiveDate = start.ToString("yyyy-MM-dd"), times });

        var after = await MedicinesController.MapWithStock(db, medicine, patient);
        return Ok(after);
    }

    /// <summary>A medicine as it was scheduled on a date (the version in force then).</summary>
    static Medicine ScheduleVersionsView(Medicine m, DateOnly date)
    {
        var v = ScheduleVersions.On(m, date) ?? ScheduleVersions.Current(m);
        return new Medicine { TimesJson = JsonSerializer.Serialize(v.Times) };
    }

    /// <summary>
    /// Closes the schedule in force before <paramref name="start"/> and makes the new times the
    /// current version from <paramref name="start"/>. Versions that would only have started on or
    /// after <paramref name="start"/> (an earlier change not yet in effect) are replaced.
    /// </summary>
    internal static void ApplyNewVersion(Medicine m, DateOnly start, List<string> times, string? firstDoseTime, string reason)
    {
        var all = ScheduleVersions.All(m);
        var kept = all.Where(v => v.ValidFrom < start).ToList();
        if (kept.Count > 0)
        {
            var last = kept[^1];
            kept[^1] = last with
            {
                ValidTo = last.ValidTo is { } to && to < start ? to : start,
                EndReason = reason,
                EndedAt = Clock.UtcNow
            };
        }
        ScheduleVersions.SetPast(m, kept);
        m.PreviousTimesJson = kept.Count > 0 ? JsonSerializer.Serialize(kept[^1].Times) : null;
        m.TimesJson = JsonSerializer.Serialize(times);
        m.ScheduleValidFrom = start == m.StartDate ? null : start;
        m.FirstDoseTime = firstDoseTime;
    }

    /// <summary>
    /// Records a refill: adds stock in the medicine's unit (tablets, ml…) and keeps a permanent
    /// trail entry (who, when, how much, pharmacy, note, stock after).
    /// </summary>
    /// <param name="id">Medicine id.</param>
    /// <param name="request">Quantity (&gt; 0), optional date (not in the future), pharmacy and note.</param>
    /// <response code="200">New stock level and the trail entry.</response>
    /// <response code="400">Invalid quantity or date.</response>
    /// <response code="403">No access.</response>
    /// <response code="404">Medicine not found.</response>
    [HttpPost("{id:guid}/refill")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Refill(Guid id, RefillRequest request)
    {
        var medicine = await db.Medicines.FindAsync(id);
        if (medicine is null)
            return NotFound();
        if (!await access.CanAccessPatientAsync(CurrentUserId, medicine.PatientId))
            return Forbid();
        if (request.Quantity < 0)
            return BadRequestMessage("The amount added can't be negative. Enter more than 0.");
        if (request.Quantity == 0 || request.Quantity > 100000)
            return BadRequestMessage("Enter how much you added (more than 0).");
        var at = Clock.UtcNow;
        if (!string.IsNullOrWhiteSpace(request.Date))
        {
            if (!DateOnly.TryParse(request.Date, out var d) || d > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))
                return BadRequestMessage("Choose a valid refill date (not in the future).");
            at = new DateTimeOffset(d.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        }

        var (_, unit) = DoseQuantity.Parse(medicine.DoseAmount, medicine.Form);
        medicine.StockUnit = unit;
        medicine.StockQuantity += request.Quantity;
        medicine.LastRefillAt = at;
        StockPlanner.SyncDoses(medicine);
        await RefillNotices.ResolveIfStockedAsync(db, medicine);
        var actor = await db.Users.Where(u => u.Id == CurrentUserId).Select(u => u.DisplayName).FirstOrDefaultAsync() ?? "Someone";
        var log = new RefillLog
        {
            MedicineId = medicine.Id,
            PatientId = medicine.PatientId,
            Kind = "refill",
            Quantity = request.Quantity,
            Unit = unit,
            StockAfter = medicine.StockQuantity,
            Pharmacy = (request.Pharmacy ?? "").Trim(),
            Note = (request.Note ?? "").Trim(),
            ActorUserId = CurrentUserId,
            ActorName = actor,
            At = at
        };
        db.RefillLogs.Add(log);
        await audit.RecordAsync(CurrentUserId, "medicine", medicine.Id, "refilled",
            $"{medicine.Name}: +{DoseQuantity.Format(request.Quantity, unit)} (now {DoseQuantity.Format(medicine.StockQuantity, unit)})",
            medicine.PatientId, medicine.Id, request.Note, new { request.Quantity, unit, stockAfter = medicine.StockQuantity, request.Pharmacy });
        await db.SaveChangesAsync();
        return Ok(new { medicine.Id, medicine.StockQuantity, StockUnit = unit, DosesLeft = medicine.SupplyCount, Entry = new { log.Id, log.Kind, log.Quantity, log.Unit, log.StockAfter, log.Pharmacy, log.Note, log.ActorName, log.At } });
    }
}
