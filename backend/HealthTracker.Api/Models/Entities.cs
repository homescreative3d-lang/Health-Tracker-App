using HealthTracker.Api.Infrastructure;

namespace HealthTracker.Api.Models;
/// <summary>A registered account (caregiver or self-managing patient), with reminder preferences.</summary>
public class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    /// <summary>IANA time zone used for schedules and reminders.</summary>
    public string TimeZoneId { get; set; } = "Asia/Kolkata";
    /// <summary>Minutes before a dose that the first reminder is sent (0 disables).</summary>
    public int NotificationLeadMinutes { get; set; } = 15;
    /// <summary>Interval between repeated reminders before the dose time.</summary>
    public int NotificationRepeatMinutes { get; set; } = 5;
    public bool FinalNotificationEnabled { get; set; } = true;
    public string AlertMode { get; set; } = "notification";
    /// <summary>Sessions started before this are refused (set when the password is reset).</summary>
    public DateTimeOffset? SessionsValidFrom { get; set; }
    /// <summary>Data is kept on the server too. Only people who use Tended alone can turn it off.</summary>
    public bool CloudSync { get; set; } = true;
    /// <summary>Object-storage key of the photo (not a URL; signed URLs are generated per response).</summary>
    public string? ProfileImageUrl { get; set; }
    /// <summary>Phone in E.164 format with country code, e.g. +919845012345 (optional).</summary>
    public string Phone { get; set; } = "";
    /// <summary>Per-user override of the daily AI scan limit (null uses <c>ai.scanDailyLimit</c> in ServerSettings).</summary>
    public int? AiScanDailyLimit { get; set; }
    /// <summary>Soft delete: the account is closed but the row is kept; signing up again with the same email reactivates it.</summary>
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// May sign in on the Enterprise page and create organisations. Given once to every account
    /// that existed when Enterprise launched; new sign-ups never get it.
    /// </summary>
    public bool EnterpriseAccess { get; set; }
    /// <summary>Created by an organisation: must set a password on first sign-in (with the setup code).</summary>
    public bool MustSetPassword { get; set; }
    /// <summary>The organisation that created this account, if any.</summary>
    public Guid? CreatedByOrganizationId { get; set; }
    /// <summary>Hash of the one-time setup code for the first sign-in (never stored in plain text).</summary>
    public string? SetupCodeHash { get; set; }
    public DateTimeOffset? SetupCodeExpiresAt { get; set; }
    /// <summary>
    /// The user started their own individual profile. Accounts linked to a patient record (e.g. made
    /// by an organisation) are read-only until then; afterwards only the linked records stay read-only.
    /// </summary>
    public bool IndividualProfile { get; set; }
    /// <summary>Failed sign-ins in a row (reset on success); the account locks for a while after too many.</summary>
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    /// <summary>
    /// When the person proved they own <see cref="Email"/> (code, reset link or Google). Null for accounts
    /// made before this was checked; those are never linked to a patient by email until they confirm.
    /// </summary>
    public DateTimeOffset? EmailConfirmedAt { get; set; }
    /// <summary>The connected Google account's permanent id (<c>sub</c>), if any.</summary>
    public string? GoogleSubject { get; set; }
}

/// <summary>
/// A code emailed to someone who has to prove they own an address. For a new account this row holds the
/// details until the code is entered: nothing is added to <see cref="AppUser"/> before that.
/// </summary>
public class EmailCode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    /// <summary>Salted hash; the code itself is only in the email.</summary>
    public string CodeHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    /// <summary>Wrong codes entered so far, across resends.</summary>
    public int Attempts { get; set; }
    public int Sends { get; set; }
    /// <summary>The existing account being confirmed; null when signing up.</summary>
    public Guid? UserId { get; set; }
    public string DisplayName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? TimeZoneId { get; set; }
    public string PasswordHash { get; set; } = "";
    /// <summary>Google account to connect once the code is entered.</summary>
    public string? GoogleSubject { get; set; }
}

/// <summary>A person whose medicines are tracked. Owned by one user; shared with that user's approved family members.</summary>
public class Patient
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public DateOnly? Dob { get; set; }
    /// <summary>JSON array of condition names.</summary>
    public string ConditionsJson { get; set; } = "[]";
    public string Notes { get; set; } = "";
    public string? Relationship { get; set; }
    public string Mobile { get; set; } = "";
    /// <summary>Optional email. When a user with this email signs in or signs up, they are linked to this patient (read-only portal).</summary>
    public string Email { get; set; } = "";
    /// <summary>User linked as this patient (patient portal). Linked users are read-only until unlinked.</summary>
    public Guid? LinkedUserId { get; set; }
    /// <summary>Set by the caregiver/admin: the linked patient may mark their own doses taken/skipped.</summary>
    public bool CanMarkOwnDoses { get; set; }
    public string Doctor { get; set; } = "";
    public string MedicalHistory { get; set; } = "";
    /// <summary>Object-storage key of the photo (not a URL; signed URLs are generated per response).</summary>
    public string? ProfileImageUrl { get; set; }
    public string? DoctorPhotoUrl { get; set; }
    /// <summary>JSON array of stored attachment metadata (name, MIME type, key, size).</summary>
    public string AttachmentsJson { get; set; } = "[]";
    /// <summary>
    /// Set for patients of an organisation: access then follows organisation roles and
    /// assignments (not the creator's family), and the patient's own login sees it read-only.
    /// </summary>
    public Guid? OrganizationId { get; set; }
    /// <summary>Soft-removed from the organisation (kept for the audit trail).</summary>
    public bool IsArchived { get; set; }
}

/// <summary>A medicine schedule definition; daily <see cref="DoseEvent"/> rows are generated from it.</summary>
public class Medicine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PatientId { get; set; }
    public string Name { get; set; } = "";
    public string Strength { get; set; } = "";
    public string Form { get; set; } = "Pill";
    public string Condition { get; set; } = "";
    /// <summary><c>daily</c>, <c>everyOtherDay</c>, <c>specificDays</c> or <c>recurringCycle</c>.</summary>
    public string FrequencyPattern { get; set; } = "daily";
    /// <summary>JSON array of weekday codes (<c>Mon</c>..<c>Sun</c>) for <c>specificDays</c>.</summary>
    public string SpecificDaysJson { get; set; } = "[]";
    public int CycleEvery { get; set; } = 1;
    public string CycleUnit { get; set; } = "days";
    /// <summary>JSON array of dose times in <c>HH:mm</c>.</summary>
    public string TimesJson { get; set; } = "[\"08:00\"]";
    public string Liquid { get; set; } = "No liquid needed";
    public bool WithFood { get; set; }
    public DateOnly StartDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    /// <summary><c>ongoing</c>, or a finite duration measured by <see cref="DurationValue"/>/<see cref="DurationUnit"/>.</summary>
    public string DurationType { get; set; } = "ongoing";
    public int DurationValue { get; set; } = 30;
    public string DurationUnit { get; set; } = "days";
    /// <summary>Doses remaining; decremented when a dose is taken.</summary>
    public int SupplyCount { get; set; } = 30;
    /// <summary>A refill reminder is sent when supply falls to this level.</summary>
    public int RefillThreshold { get; set; } = 7;
    public bool IsRecurring { get; set; } = true;
    /// <summary>First paused date (inclusive).</summary>
    public DateOnly? PauseStartDate { get; set; }
    /// <summary>Last paused date (inclusive); null means paused until resumed.</summary>
    public DateOnly? PauseEndDate { get; set; }

    /// <summary>How much to take per dose, e.g. "½ tablet", "5 ml", "2 puffs" (required for new medicines).</summary>
    public string DoseAmount { get; set; } = "";

    /// <summary>Stock on hand in <see cref="StockUnit"/> (source of truth; <see cref="SupplyCount"/> is derived).</summary>
    public decimal StockQuantity { get; set; }

    /// <summary>Unit of stock: tablet, ml, drops, puffs, units, sachet, g… (parsed from the dose amount).</summary>
    public string StockUnit { get; set; } = "";

    /// <summary>Who prescribed it (defaults to the patient's doctor in reports).</summary>
    public string PrescribedBy { get; set; } = "";

    /// <summary>When stock was last added (first fill or refill).</summary>
    public DateTimeOffset? LastRefillAt { get; set; }

    /// <summary>
    /// First date this medicine no longer occurs (null while it runs). Before schedules were
    /// versioned, a reschedule ended the old record here and copied it; those copies are merged
    /// back into one medicine at startup (see <c>ScheduleVersionMigration</c>).
    /// </summary>
    public DateOnly? EndedOn { get; set; }

    /// <summary>Legacy: the record this one was copied from by an old-style reschedule (null after migration).</summary>
    public Guid? RescheduledFromId { get; set; }

    /// <summary>
    /// First date the current schedule (times and frequency on this row) applies; null means
    /// since <see cref="StartDate"/>. Earlier schedules are in <see cref="ScheduleHistoryJson"/>.
    /// </summary>
    public DateOnly? ScheduleValidFrom { get; set; }

    /// <summary>
    /// JSON array of the medicine's earlier schedules, each with <c>validFrom</c> and an exclusive
    /// <c>validTo</c> (see <c>Domain.ScheduleVersion</c>). Stock, pauses and history stay on this one row.
    /// </summary>
    public string ScheduleHistoryJson { get; set; } = "[]";

    /// <summary>JSON array of the dose times before the schedule was rescheduled (shown as "was 8:00 AM").</summary>
    public string? PreviousTimesJson { get; set; }

    /// <summary>
    /// Local <c>HH:mm</c> time the medicine was added (or its schedule changed) on the first day of
    /// the current schedule. On that day only dose times later than this are scheduled, so adding a
    /// medicine in the evening simply skips today's morning dose instead of creating a missed one.
    /// </summary>
    public string? FirstDoseTime { get; set; }
}

/// <summary>One scheduled dose of a medicine on a date/time, and what happened to it.</summary>
/// <remarks>Status: <c>pending</c>, <c>taken</c>, <c>skipped</c>, <c>missed</c> or <c>rescheduled</c>.</remarks>
public class DoseEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PatientId { get; set; }
    public Guid MedicineId { get; set; }
    public DateOnly Date { get; set; }
    public string Time { get; set; } = "08:00";
    /// <summary>Lifecycle status (see class remarks for allowed values).</summary>
    public string Status { get; set; } = "pending";
    public DateTimeOffset? TakenAt { get; set; }
    public string? SkipReason { get; set; }
    public DateOnly? RescheduleTo { get; set; }
    /// <summary>User who last took/skipped/undid the dose.</summary>
    public Guid? ActionedByUserId { get; set; }
    public DateTimeOffset? MissedAt { get; set; }

    /// <summary>Target time (<c>HH:mm</c>) when this dose was moved; pairs with <see cref="RescheduleTo"/>.</summary>
    public string? RescheduleToTime { get; set; }

    /// <summary>For a dose created by rescheduling: the original dose it replaces.</summary>
    public Guid? RescheduledFromId { get; set; }
}

/// <summary>A sharing group; approved members can access each other's patients.</summary>
public class Family
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "My Family";
    /// <summary>The family's admin (creator, or whoever the admin handed the role to).</summary>
    public Guid OwnerUserId { get; set; }
    /// <summary>Object-storage key of the family picture.</summary>
    public string? PhotoKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Membership of a user in a family.</summary>
public class FamilyMember
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyId { get; set; }
    public Guid UserId { get; set; }
    public string Status { get; set; } = "approved";
    /// <summary><c>admin</c> (one per family) or <c>member</c>.</summary>
    public string Role { get; set; } = "member";
    /// <summary>Granted by the admin: may add/remove members and edit the family.</summary>
    public bool CanManageMembers { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>An invitation to join a family, pending until the invitee responds.</summary>
public class FamilyInvite
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyId { get; set; }
    public Guid InviterUserId { get; set; }
    public Guid InviteeUserId { get; set; }
    /// <summary>Lifecycle status (see class remarks for allowed values).</summary>
    public string Status { get; set; } = "pending";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>An in-app notification (dose reminders, missed doses, refills, invitations).</summary>
public class AppNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string DataJson { get; set; } = "{}";
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>
    /// When the situation the alert describes was cleared by the event that clears it (for a refill
    /// reminder: stock back above the threshold). Resolved alerts stay in the list, greyed out.
    /// </summary>
    public DateTimeOffset? ResolvedAt { get; set; }
    /// <summary>What resolved it, e.g. "Refilled: 30 tablets in stock".</summary>
    public string? ResolvedReason { get; set; }
}

/// <summary>A browser/device Web Push subscription.</summary>
public class PushSubscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Endpoint { get; set; } = "";
    public string P256dh { get; set; } = "";
    public string Auth { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Reservation and outcome of one reminder delivery; its unique index prevents duplicate sends.</summary>
public class NotificationDelivery
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid? DoseEventId { get; set; }
    public string Type { get; set; } = "";
    public DateTimeOffset ScheduledFor { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    /// <summary>Lifecycle status (see class remarks for allowed values).</summary>
    public string Status { get; set; } = "pending";
    public string? Error { get; set; }
}

/// <summary>A single-use password reset token (only the SHA-256 hash is stored).</summary>
public class PasswordResetToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public bool Used { get; set; }
}

/// <summary>Server-wide key/value settings (e.g. generated Web Push VAPID keys). Never exposed by the API except public values.</summary>
public class ServerSetting
{
    /// <summary>Setting name (primary key).</summary>
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// One dated entry in a patient's medical history (diagnosis, prescription, procedure, allergy,
/// lab result or note). Entries can be typed in or extracted from a prescription image and then
/// reviewed by the user before saving.
/// </summary>
public class MedicalRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PatientId { get; set; }
    /// <summary>When it happened (may be unknown).</summary>
    public DateOnly? Date { get; set; }
    /// <summary><c>diagnosis</c>, <c>prescription</c>, <c>procedure</c>, <c>allergy</c>, <c>lab</c>, <c>vaccination</c> or <c>note</c>.</summary>
    public string Type { get; set; } = "note";
    public string Title { get; set; } = "";
    public string Details { get; set; } = "";
    public string Doctor { get; set; } = "";
    public string Facility { get; set; } = "";
    /// <summary>JSON array of prescribed items: name, strength, dose, frequency, duration, instructions.</summary>
    public string MedicinesJson { get; set; } = "[]";
    /// <summary>Object-storage key of the source image/PDF (e.g. the scanned prescription).</summary>
    public string? SourceKey { get; set; }
    public string? SourceMimeType { get; set; }
    /// <summary>True when the content came from AI extraction (always reviewed by a person before saving).</summary>
    public bool AiExtracted { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = Clock.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Immutable audit trail entry: who did what, when, why, and what changed. Written for every
/// dose action (take/skip/undo/reschedule) and medicine change (add/edit/delete/pause/resume/
/// reschedule) and shown in History → Changes and on medicine/dose cards.
/// </summary>
public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? PatientId { get; set; }
    /// <summary><c>dose</c> or <c>medicine</c>.</summary>
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
    /// <summary>Medicine involved (lets a medicine card show every change across its doses).</summary>
    public Guid? MedicineId { get; set; }
    /// <summary>e.g. <c>taken</c>, <c>skipped</c>, <c>undone</c>, <c>rescheduled</c>, <c>paused</c>, <c>resumed</c>, <c>created</c>, <c>updated</c>, <c>deleted</c>, <c>schedule_changed</c>.</summary>
    public string Action { get; set; } = "";
    public Guid ActorUserId { get; set; }
    /// <summary>Actor's name at the time (kept even if they later rename or delete their account).</summary>
    public string ActorName { get; set; } = "";
    public string Reason { get; set; } = "";
    /// <summary>Short human summary, e.g. "Moved from Fri 8:00 AM to Fri 3:00 PM".</summary>
    public string Summary { get; set; } = "";
    /// <summary>JSON with before/after values.</summary>
    public string DetailsJson { get; set; } = "{}";
    public DateTimeOffset At { get; set; } = Clock.UtcNow;
    /// <summary>The organisation the change (or view) belongs to, for the organisation's audit log.</summary>
    public Guid? OrganizationId { get; set; }
}

/// <summary>A switchable feature (DB-driven). All features default to on.</summary>
public class FeatureFlag
{
    /// <summary>Feature key, e.g. <c>prescription_scan</c> (primary key).</summary>
    public string Key { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string Description { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Per-user override of a feature flag (wins over the global value).</summary>
public class UserFeatureOverride
{
    public Guid UserId { get; set; }
    public string Key { get; set; } = "";
    public bool Enabled { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Stock movement trail for a medicine: the first fill, every refill and manual adjustments,
/// with who did it, when, quantity and the resulting stock. Never deleted.
/// </summary>
public class RefillLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MedicineId { get; set; }
    public Guid PatientId { get; set; }
    /// <summary><c>initial</c> (first fill), <c>opening</c> (stock that existed before tracking), <c>refill</c> or <c>adjustment</c>.</summary>
    public string Kind { get; set; } = "refill";
    /// <summary>Quantity added (negative for downward adjustments).</summary>
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "";
    public decimal StockAfter { get; set; }
    public string Pharmacy { get; set; } = "";
    public string Note { get; set; } = "";
    public Guid ActorUserId { get; set; }
    public string ActorName { get; set; } = "";
    /// <summary>When the stock was obtained (user-supplied, defaults to now).</summary>
    public DateTimeOffset At { get; set; } = Clock.UtcNow;
}

/// <summary>One AI scan attempt, used to enforce the per-user daily limit.</summary>
public class AiScanLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public bool Succeeded { get; set; }
}

/// <summary>A change a phone sent, kept so that sending it again has no effect.</summary>
public class SyncedOperation
{
    /// <summary>Id the phone gave the change.</summary>
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    /// <summary>HTTP status and body of the first answer.</summary>
    public int Status { get; set; }
    public string Response { get; set; } = "";
    /// <summary>Someone else had already recorded something different.</summary>
    public bool Conflict { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
