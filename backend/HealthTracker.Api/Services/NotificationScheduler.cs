using System.Text.Json;
using HealthTracker.Api.Data;
using HealthTracker.Api.Domain;
using HealthTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Services;
/// <summary>
/// Background service that sends dose reminders, "due now", missed-dose and refill alerts.
/// </summary>
/// <remarks>
/// Runs every 20 seconds when <c>NotificationRuntimeConfig.ActiveProvider</c> is <c>dotnet</c>
/// (a Go implementation can take over by switching the provider). Each tick uses its own DI
/// scope, so it leases a pooled <c>AppDbContext</c> backed by the shared connection pool.
/// Deliveries are reserved in <c>NotificationDeliveries</c> before sending so each reminder is
/// sent at most once even if ticks overlap or the service restarts.
/// </remarks>
/// <param name="scopes">Creates a DI scope per tick.</param>
/// <param name="log">Logger.</param>
public class NotificationScheduler(IServiceScopeFactory scopes, ILogger<NotificationScheduler> log) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(20);

    /// <summary>When the last pass finished (UTC); shown by <c>/api/health</c>.</summary>
    public static DateTimeOffset? LastRunAt { get; private set; }

    /// <summary>How long the last pass took.</summary>
    public static TimeSpan? LastRunDuration { get; private set; }

    /// <summary>Provider that was active on the last pass (<c>dotnet</c>, <c>go</c> or <c>disabled</c>).</summary>
    public static string LastProvider { get; private set; } = "unknown";

    /// <summary>Number of users/doses that failed in the last pass (each is skipped, not the whole pass).</summary>
    public static int LastRunErrors { get; private set; }

    /// <summary>Most recent error message (no personal data).</summary>
    public static string? LastError { get; private set; }

    /// <summary>
    /// Main loop: waits one interval after startup, then runs a tick every interval until shutdown.
    /// Errors are logged and the loop continues.
    /// </summary>
    /// <param name="stoppingToken">Signals application shutdown.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(PollInterval, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var started = DateTimeOffset.UtcNow;
                var errors = await Tick(scope.ServiceProvider, log, stoppingToken);
                LastRunErrors = errors;
                LastRunDuration = DateTimeOffset.UtcNow - started;
                LastRunAt = DateTimeOffset.UtcNow;
                await ReminderAlerts.CheckAsync(scope.ServiceProvider, log, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                log.LogError(ex, "Notification scheduler failed");
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    /// <summary>
    /// One scheduling pass over every user and every patient they can access.
    /// </summary>
    /// <param name="services">Scoped service provider for this tick.</param>
    /// <param name="cancellationToken">Shutdown token.</param>
    /// <returns>Number of users/doses skipped because of an error.</returns>
    private static async Task<int> Tick(IServiceProvider services, ILogger log, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var access = services.GetRequiredService<IPatientAccessService>();
        var schedulerProvider = await db.Database.SqlQueryRaw<string>("""
                SELECT "ActiveProvider" AS "Value"
                FROM "NotificationRuntimeConfig"
                WHERE "Id" = 1 AND "Enabled" = TRUE
                """).FirstOrDefaultAsync(cancellationToken);
        LastProvider = schedulerProvider ?? "disabled";
        if (!string.Equals(schedulerProvider, "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var errors = 0;

        var push = services.GetRequiredService<IPushNotificationService>();
        var now = DateTimeOffset.UtcNow;
        var users = await db.Users.AsNoTracking().Where(u => !u.IsDeleted).ToListAsync(cancellationToken);
        foreach (var user in users)
        {
            // BUG-02: one failing record used to abort the whole pass, so dose reminders stopped for
            // every user after it (refill alerts, created earlier in the loop, still arrived). Each
            // user is now isolated: errors are logged and the pass continues.
            try
            {
                errors += await ProcessUser(db, access, push, user, now, log, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors++;
                LastError = ex.Message;
                log.LogError(ex, "Reminders failed for user {UserId}", user.Id);
                db.ChangeTracker.Clear();
            }
        }

        return errors;
    }

    /// <summary>Processes one user's patients and medicines for the current pass.</summary>
    /// <returns>Number of doses skipped because of an error.</returns>
    private static async Task<int> ProcessUser(AppDbContext db, IPatientAccessService access, IPushNotificationService push, AppUser user, DateTimeOffset now, ILogger log, CancellationToken cancellationToken)
    {
        var errors = 0;
        {
            var timeZone = DoseSchedule.ResolveTimeZone(user.TimeZoneId);
            var localNow = TimeZoneInfo.ConvertTime(now, timeZone);
            var localDate = DateOnly.FromDateTime(localNow.DateTime);
            var ownerIds = await access.GetAccessibleOwnerIdsAsync(user.Id, cancellationToken);
            // Caregivers get reminders for the individual patients they can access, organisation
            // staff for the organisation patients assigned to them, and linked patients for their own record.
            var assignedIds = await db.PatientAssignments
                .Where(a => a.UserId == user.Id && a.RemovedAt == null)
                .Join(db.OrgMembers.Where(m => m.UserId == user.Id && m.Status == "active"), a => a.OrganizationId, m => m.OrganizationId, (a, _) => a.PatientId)
                .ToListAsync(cancellationToken);
            var patients = await db.Patients.Where(patient => !patient.IsArchived &&
                ((patient.OrganizationId == null && ownerIds.Contains(patient.UserId)) || patient.LinkedUserId == user.Id || assignedIds.Contains(patient.Id)))
                .ToListAsync(cancellationToken);
            // With sync off the server's copy is out of date, and a reminder worked out from it could ask
            // someone to take a dose they already took. Their phone rings instead.
            if (!user.CloudSync)
                patients.RemoveAll(patient => patient.UserId == user.Id && patient.OrganizationId == null);
            foreach (var patient in patients)
            {
                var medicines = await db.Medicines.Where(medicine => medicine.PatientId == patient.Id).ToListAsync(cancellationToken);
                foreach (var medicine in medicines)
                {
                    await SendRefillReminderIfNeeded(db, push, user, patient, medicine, localDate, timeZone, cancellationToken);
                    if (!DoseSchedule.Occurs(medicine, localDate))
                    {
                        continue;
                    }

                    var doseTimes = DoseSchedule.TimesOn(medicine, localDate);
                    foreach (var doseTime in doseTimes)
                    {
                        if (!TimeOnly.TryParse(doseTime, out var timeOfDay))
                        {
                            continue;
                        }

                        var scheduledLocal = localDate.ToDateTime(timeOfDay, DateTimeKind.Unspecified);
                        var scheduledUtc = new DateTimeOffset(scheduledLocal, timeZone.GetUtcOffset(scheduledLocal)).ToUniversalTime();
                        try
                        {
                            // FirstOrDefault (not Single): a duplicate row must not stop reminders.
                            var dose = await db.DoseEvents.FirstOrDefaultAsync(item => item.PatientId == patient.Id && item.MedicineId == medicine.Id && item.Date == localDate && item.Time == doseTime, cancellationToken);
                            if (dose is null)
                            {
                                dose = new DoseEvent
                                {
                                    Id = DoseService.VirtualId(patient.Id, medicine.Id, localDate, doseTime),
                                    PatientId = patient.Id,
                                    MedicineId = medicine.Id,
                                    Date = localDate,
                                    Time = doseTime
                                };
                                db.DoseEvents.Add(dose);
                                await db.SaveChangesAsync(cancellationToken);
                            }

                            if (dose.Status is "taken" or "skipped" or "rescheduled")
                            {
                                continue;
                            }

                            await ProcessReminders(db, push, user, patient, medicine, dose, scheduledUtc, timeOfDay, now, "", cancellationToken);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            // e.g. the app created the same dose row at the same moment; next pass retries.
                            errors++;
                            LastError = ex.Message;
                            log.LogWarning(ex, "Reminder skipped for medicine {MedicineId} at {Time}", medicine.Id, doseTime);
                            db.ChangeTracker.Clear();
                        }
                    }
                }

                // Doses moved here by a reschedule aren't on the regular schedule: remind for them too.
                var movedDoses = await db.DoseEvents
                    .Where(e => e.PatientId == patient.Id && e.Date == localDate && e.RescheduledFromId != null && (e.Status == "pending" || e.Status == "missed"))
                    .ToListAsync(cancellationToken);
                foreach (var moved in movedDoses)
                {
                    var medicine = medicines.FirstOrDefault(m => m.Id == moved.MedicineId);
                    if (medicine is null || !TimeOnly.TryParse(moved.Time, out var movedTime))
                        continue;
                    var movedUtc = DoseSchedule.ScheduledAt(localDate, moved.Time, timeZone).ToUniversalTime();
                    await ProcessReminders(db, push, user, patient, medicine, moved, movedUtc, movedTime, now, " (rescheduled)", cancellationToken);
                }
            }
        }

        return errors;
    }

    /// <summary>
    /// Sends the lead-time reminders, the on-time alert and the missed-dose alert for one dose,
    /// and marks it missed once its time passes. Shared by scheduled and rescheduled doses;
    /// <c>label</c> is appended to message text (e.g. " (rescheduled)").
    /// </summary>
    private static async Task ProcessReminders(AppDbContext db, IPushNotificationService push, AppUser user, Patient patient, Medicine medicine, DoseEvent dose, DateTimeOffset scheduledUtc, TimeOnly timeOfDay, DateTimeOffset now, string label, CancellationToken cancellationToken)
    {
        var minutesUntilDose = (scheduledUtc - now).TotalMinutes;
        if (minutesUntilDose > 0 && user.NotificationLeadMinutes > 0 && minutesUntilDose <= user.NotificationLeadMinutes)
        {
            var repeatMinutes = Math.Max(1, user.NotificationRepeatMinutes);
            var elapsedMinutes = user.NotificationLeadMinutes - minutesUntilDose;
            var slot = (int)Math.Floor(elapsedMinutes / repeatMinutes);
            var occurrenceUtc = scheduledUtc.AddMinutes(-user.NotificationLeadMinutes + slot * repeatMinutes).ToUniversalTime();
            if (occurrenceUtc <= now && await Reserve(db, user.Id, dose.Id, "reminder", occurrenceUtc, cancellationToken))
            {
                await Deliver(db, user, patient, medicine, dose, "Medicine reminder", $"{medicine.Name} ({medicine.Strength}) for {patient.Name} is due at {timeOfDay}{label}.", "dose_reminder", occurrenceUtc, push, cancellationToken);
            }
        }

        // Catch up: a slow or delayed pass still sends the on-time alert within the first hour
        // (it used to be sent only if a pass happened in the exact minute of the dose).
        if (user.FinalNotificationEnabled && minutesUntilDose <= 0 && minutesUntilDose > -60.0 && await Reserve(db, user.Id, dose.Id, "final", scheduledUtc, cancellationToken))
        {
            await Deliver(db, user, patient, medicine, dose, "Medicine due now", $"{medicine.Name} ({medicine.Strength}) for {patient.Name} is due now{label}.", "dose_final", scheduledUtc, push, cancellationToken);
        }

        if (minutesUntilDose <= 0 && dose.Status == "pending")
        {
            dose.Status = "missed";
            dose.MissedAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }

        if (minutesUntilDose <= -1.0 && dose.Status == "missed" && await Reserve(db, user.Id, dose.Id, "missed", scheduledUtc, cancellationToken))
        {
            await Deliver(db, user, patient, medicine, dose, "Dose missed", $"{medicine.Name} ({medicine.Strength}) for {patient.Name} was not marked taken at {timeOfDay}{label}.", "dose_missed", scheduledUtc, push, cancellationToken);
        }
    }

    /// <summary>
    /// Sends at most one refill reminder per medicine per local day when supply is at or below the threshold.
    /// </summary>
    private static async Task SendRefillReminderIfNeeded(AppDbContext db, IPushNotificationService push, AppUser user, Patient patient, Medicine medicine, DateOnly localDate, TimeZoneInfo timeZone, CancellationToken cancellationToken)
    {
        // Rescheduled-away copies share stock with their replacement; only the current one reminds.
        if (!medicine.IsRecurring || medicine.SupplyCount > medicine.RefillThreshold || (medicine.EndedOn.HasValue && medicine.EndedOn <= localDate))
        {
            return;
        }

        var localMidnight = localDate.ToDateTime(TimeOnly.MinValue);
        var startUtc = new DateTimeOffset(localMidnight, timeZone.GetUtcOffset(localMidnight)).ToUniversalTime();
        var alreadyNotified = await db.Notifications.AnyAsync(notification => notification.UserId == user.Id && notification.Type == "refill_low" && notification.ResolvedAt == null && notification.CreatedAt >= startUtc && notification.DataJson.Contains(medicine.Id.ToString()), cancellationToken);
        if (alreadyNotified)
        {
            return;
        }

        db.Notifications.Add(new AppNotification { UserId = user.Id, Type = "refill_low", Title = "Refill reminder", Message = $"{medicine.Name} for {patient.Name} has {medicine.SupplyCount} doses remaining. Refill threshold: {medicine.RefillThreshold} doses.", DataJson = JsonSerializer.Serialize(new { medicineId = medicine.Id, medicineName = medicine.Name, patientId = patient.Id, patientName = patient.Name, dosesRemaining = medicine.SupplyCount, refillThreshold = medicine.RefillThreshold }) });
        await db.SaveChangesAsync(cancellationToken);
        if (!string.Equals(user.AlertMode, "alarm", StringComparison.OrdinalIgnoreCase))
            await push.SendToUsersAsync([user.Id], "Refill reminder", $"{medicine.Name} for {patient.Name} has {medicine.SupplyCount} doses remaining. Refill threshold: {medicine.RefillThreshold} doses.", "refill_low", null, cancellationToken, medicine.Form);
    }

    /// <summary>
    /// Sends a reserved reminder via Web Push, records the delivery outcome and stores the in-app
    /// notification (plus a "not delivered" notice when push fails).
    /// </summary>
    private static async Task Deliver(AppDbContext db, AppUser user, Patient patient, Medicine medicine, DoseEvent dose, string title, string body, string type, DateTimeOffset occurrenceUtc, IPushNotificationService push, CancellationToken cancellationToken)
    {
        var userId = user.Id;
        occurrenceUtc = occurrenceUtc.ToUniversalTime();
        var pushEnabled = !string.Equals(user.AlertMode, "alarm", StringComparison.OrdinalIgnoreCase);
        // The in-app notification is written first, so the bell always shows the reminder even
        // if sending the push fails or throws; the delivery row then records what push did.
        var inApp = new AppNotification { UserId = userId, Type = type, Title = title, Message = body, DataJson = JsonSerializer.Serialize(new { doseId = dose.Id, patientId = patient.Id, medicineId = medicine.Id, medicineForm = medicine.Form, type, deliveryStatus = pushEnabled ? "sending" : "skipped" }) };
        db.Notifications.Add(inApp);
        var delivery = await db.NotificationDeliveries.SingleAsync(item => item.UserId == userId && item.DoseEventId == dose.Id && item.Type == type && item.ScheduledFor == occurrenceUtc, cancellationToken);
        delivery.Status = pushEnabled ? "sending" : "skipped";
        await db.SaveChangesAsync(cancellationToken);

        var sent = false;
        string? pushError = null;
        if (pushEnabled)
        {
            try
            {
                sent = await push.SendToUsersAsync([userId], title, body, type, dose.Id, cancellationToken, medicine.Form);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                pushError = ex.Message;
            }
        }
        delivery.SentAt = pushEnabled && sent ? DateTimeOffset.UtcNow : null;
        delivery.Status = !pushEnabled ? "skipped" : sent ? "sent" : "failed";
        delivery.Error = !pushEnabled ? "Push disabled by alarm-only preference." : sent ? null : pushError ?? "No active browser push subscription or delivery failed.";
        inApp.DataJson = JsonSerializer.Serialize(new { doseId = dose.Id, patientId = patient.Id, medicineId = medicine.Id, medicineForm = medicine.Form, type, deliveryStatus = delivery.Status });
        if (pushEnabled && !sent)
        {
            // One "not delivered" notice per dose and alert type, not one per retry.
            var failureAlreadyRecorded = await db.Notifications.AnyAsync(notification =>
                notification.UserId == userId &&
                notification.Type == "notification_failed" &&
                notification.DataJson.Contains(dose.Id.ToString()) &&
                notification.DataJson.Contains(type), cancellationToken);
            if (!failureAlreadyRecorded)
            {
                db.Notifications.Add(new AppNotification { UserId = userId, Type = "notification_failed", Title = "Browser notification not delivered", Message = $"{title}: {medicine.Name} for {patient.Name}. Enable browser notifications or check the push subscription.", DataJson = JsonSerializer.Serialize(new { doseId = dose.Id, type }) });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Claims a (user, dose, type, time) delivery slot; returns false if it was already claimed.
    /// </summary>
    private static async Task<bool> Reserve(AppDbContext db, Guid userId, Guid doseId, string type, DateTimeOffset occurrenceUtc, CancellationToken cancellationToken)
    {
        occurrenceUtc = occurrenceUtc.ToUniversalTime();
        var alreadyReserved = await db.NotificationDeliveries.AnyAsync(item => item.UserId == userId && item.DoseEventId == doseId && item.Type == type && item.ScheduledFor == occurrenceUtc, cancellationToken);
        if (alreadyReserved)
        {
            return false;
        }

        db.NotificationDeliveries.Add(new NotificationDelivery { UserId = userId, DoseEventId = doseId, Type = type, ScheduledFor = occurrenceUtc });
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
