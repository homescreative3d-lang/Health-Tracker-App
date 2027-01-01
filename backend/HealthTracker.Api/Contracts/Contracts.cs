namespace HealthTracker.Api.Contracts;
/// <summary>Registration payload. <c>ConfirmEmail</c> says the app can ask for the emailed code; older apps leave it out.</summary>
public record RegisterRequest(string Email, string Password, string DisplayName, string? Phone = null, string? TimeZoneId = null, bool ConfirmEmail = false);
/// <summary>Sign-in with an email address or a mobile number (<c>Email</c> holds either).</summary>
public record LoginRequest(string Email, string Password, bool ConfirmEmail = false);
/// <summary>An emailed code is needed before signing in: send it to <c>confirm-email</c> with this id.</summary>
public record EmailCodeSentResponse(Guid ConfirmationId, string Email, int ExpiresInMinutes);
/// <summary>The code from the email.</summary>
public record ConfirmEmailRequest(Guid ConfirmationId, string Code);
/// <summary>Asks for a new code.</summary>
public record ResendCodeRequest(Guid ConfirmationId);
/// <summary>Sign-in with Google.</summary>
/// <param name="Credential">The ID token Google gave the app.</param>
/// <param name="CreateAccount">Make an account when none uses this email.</param>
/// <param name="Password">Password of the existing account, when the API asked for it to connect Google.</param>
/// <param name="TimeZoneId">The device's time zone, for a new account.</param>
public record GoogleSignInRequest(string Credential, bool CreateAccount = false, string? Password = null, string? TimeZoneId = null);
/// <summary>Which ways of signing in are set up.</summary>
public record SignInOptionsResponse(string? GoogleClientId);
/// <summary>First sign-in of an account an organisation created: the one-time setup code and the new password.</summary>
public record FirstLoginRequest(string Identifier, string SetupCode, string NewPassword);
/// <summary>An organisation the user belongs to, with their role there.</summary>
public record OrgMembershipResponse(Guid Id, string Name, string Role);
/// <summary>Signed-in session: the user and a JWT bearer token (8 hours).</summary>
public record AuthResponse(UserResponse User, string Token, bool IsNewUser = false);
/// <summary>Public user profile; <c>ProfileImageUrl</c> is a signed URL valid for one hour.</summary>
public record UserResponse(Guid Id, string Email, string DisplayName, string TimeZoneId = "Asia/Kolkata", string? ProfileImageUrl = null, string Phone = "", bool IsLinkedPatient = false, List<Guid>? LinkedPatientIds = null, bool CanMarkOwnDoses = false,
    bool EnterpriseAccess = false, List<OrgMembershipResponse>? Organizations = null, bool IndividualProfile = false, string? CreatedByOrganization = null, List<Guid>? OrgPatientIds = null);
/// <summary>An attachment: send <c>DataUrl</c> to upload a new file, or <c>Key</c> to keep an existing one.</summary>
public record PatientAttachmentRequest(string Name, string MimeType, string? DataUrl = null, string? Key = null);
/// <summary>Patient create/update payload. Images are base64 data URLs (new), storage keys (keep) or empty (remove).</summary>
public record PatientRequest(string Name, string? Dob, List<string> Conditions, string Notes, string? Relationship, string Mobile = "", string Doctor = "", string MedicalHistory = "", string ProfileImageUrl = "", string DoctorPhotoUrl = "", List<PatientAttachmentRequest>? Attachments = null, string? Email = null);
/// <summary>Medicine create/update payload. Dates are <c>YYYY-MM-DD</c>; times are <c>HH:mm</c>.</summary>
public record MedicineRequest(string Name, string Strength, string Form, string Condition, string FrequencyPattern, List<string> SpecificDays, int CycleEvery, string CycleUnit, List<string> Times, string Liquid, bool WithFood, string StartDate, string DurationType, int DurationValue, string DurationUnit, int SupplyCount, int RefillThreshold, bool IsRecurring = true, string? DoseAmount = null, decimal? StockQuantity = null, string? PrescribedBy = null);
/// <summary>A medicine with its schedule, supply and pause range.</summary>
public record MedicineResponse(Guid Id, string PatientId, string PatientName, string Name, string Strength, string Form, string Condition, string FrequencyPattern, List<string> SpecificDays, int CycleEvery, string CycleUnit, List<string> Times, string Liquid, bool WithFood, string StartDate, string DurationType, int DurationValue, string DurationUnit, int SupplyCount, int RefillThreshold, bool IsRecurring, string? PauseStartDate, string? PauseEndDate, string? EndedOn = null, Guid? RescheduledFromId = null, List<string>? PreviousTimes = null, string DoseAmount = "", decimal StockQuantity = 0, string StockUnit = "", decimal PerDose = 1, int? DaysLeft = null, string? RunOutDate = null, string StockStatus = "ok", string PrescribedBy = "", DateTimeOffset? LastRefillAt = null, string? ScheduleValidFrom = null, List<ScheduleVersionResponse>? ScheduleHistory = null);
/// <summary>One version of a medicine's schedule: times in force from <c>ValidFrom</c> until (not including) <c>ValidTo</c>; the reason it was changed.</summary>
public record ScheduleVersionResponse(string ValidFrom, string? ValidTo, List<string> Times, string? ChangeReason);
/// <summary>One dose for a day, with status and who actioned it.</summary>
public record DoseResponse(Guid Id, Guid MedicineId, string PatientId, string PatientName, string MedName, string Strength, string Form, string Condition, string Time, string Liquid, bool WithFood, string Status, DateTimeOffset? TakenAt, string? SkipReason, string? RescheduleTo, Guid? ActionedByUserId, string? ActionedByName, string? RescheduleToTime = null, Guid? RescheduledFromId = null, string? RescheduledFromDate = null, string? RescheduledFromTime = null, string? Date = null, List<AuditEntryResponse>? History = null, string DoseAmount = "", bool IsVirtual = false);
/// <summary>Reason for skipping a dose.</summary>
public record ReasonRequest(string Reason);
/// <summary>Where to move one dose: date (<c>YYYY-MM-DD</c>) and time (<c>HH:mm</c>, defaults to the original time).</summary>
public record RescheduleRequest(string Date, string? Time = null, string? Reason = null);

/// <summary>New dose times for a medicine, effective from a date (<c>YYYY-MM-DD</c>) onwards.</summary>
public record RescheduleMedicineRequest(string EffectiveDate, List<string> Times, string? Reason = null);
/// <summary>Name for a new family.</summary>
public record FamilyCreateRequest(string Name);
/// <summary>New family name and picture (data URL to upload, existing value to keep, empty to remove).</summary>
public record FamilyUpdateRequest(string Name, string? PhotoUrl);

/// <summary>Whether a member may add/remove members and edit the family.</summary>
public record FamilyPermissionRequest(bool CanManageMembers);

/// <summary>User to invite to the family.</summary>
public record FamilyInviteRequest(Guid UserId);
/// <summary>Answer to a family invitation.</summary>
public record FamilyInviteResponse(bool Accept);
/// <summary>Web Push subscription keys from the browser.</summary>
public record PushSubscriptionRequest(string Endpoint, string P256dh, string Auth);
/// <summary>Reminder timing settings.</summary>
public record NotificationSettingsRequest(string TimeZoneId, int LeadMinutes, int RepeatMinutes, bool FinalNotificationEnabled, string? AlertMode = null);
/// <summary>A dose history row.</summary>
public record HistoryResponse(Guid Id, string PatientId, string PatientName, string MedicineId, string MedicineName, string Time, string Date, string Status, DateTimeOffset? TakenAt, string? SkipReason, Guid? ActionedByUserId, string? ActionedByName);
/// <summary>Pause range; omit <c>EndDate</c> to pause until resumed.</summary>
public record PauseMedicineRequest(string StartDate, string? EndDate, string? Reason = null);
/// <summary>Email to send a reset link to.</summary>
public record ForgotPasswordRequest(string Email);
/// <summary>Display name and photo for the signed-in user.</summary>
public record ProfileUpdateRequest(string DisplayName, string? ProfileImageUrl, string? Phone = null);
/// <summary>Reset token from the email link and the new password.</summary>
public record ResetPasswordRequest(string Token, string NewPassword);

/// <summary>A prescribed item on a medical record.</summary>
public record MedicalRecordMedicine(string Name, string? Strength, string? Dose, string? Frequency, string? Duration, string? Instructions);

/// <summary>Create/update payload for a medical history entry.</summary>
/// <param name="Date">YYYY-MM-DD or empty when unknown.</param>
/// <param name="Type">diagnosis, prescription, procedure, allergy, lab, vaccination or note.</param>
/// <param name="Title">Short title shown on the timeline.</param>
/// <param name="Details">Free-text details.</param>
/// <param name="Doctor">Doctor / prescriber.</param>
/// <param name="Facility">Clinic or hospital.</param>
/// <param name="Medicines">Prescribed items (prescriptions).</param>
/// <param name="SourceDataUrl">Optional new source image/PDF as a data URL (replaces the current one).</param>
/// <param name="RemoveSource">True to remove the current source file.</param>
/// <param name="AiExtracted">True when the content came from a reviewed AI scan.</param>
public record MedicalRecordRequest(string? Date, string Type, string Title, string? Details, string? Doctor, string? Facility, List<MedicalRecordMedicine>? Medicines, string? SourceDataUrl, bool RemoveSource = false, bool AiExtracted = false);

/// <summary>A prescription or medical document to scan (image or PDF data URL, max 10 MB).</summary>
public record ExtractRequest(string DataUrl);

/// <summary>An audit trail entry as shown to users.</summary>
public record AuditEntryResponse(Guid Id, string EntityType, Guid EntityId, Guid? MedicineId, Guid? PatientId, string Action, string ActorName, string Reason, string Summary, DateTimeOffset At);

/// <summary>Patient portal settings set by the caregiver/admin.</summary>
public record PatientPortalRequest(bool CanMarkOwnDoses);

/// <summary>Turns a feature on/off globally, or for one user (null removes the override).</summary>
public record FeatureToggleRequest(bool? Enabled);

/// <summary>Stock added to a medicine (in its stock unit, e.g. tablets or ml).</summary>
/// <param name="Quantity">Amount added (greater than 0).</param>
/// <param name="Date">When it was obtained (YYYY-MM-DD, defaults to today; not in the future).</param>
/// <param name="Pharmacy">Optional pharmacy name.</param>
/// <param name="Note">Optional note.</param>
public record RefillRequest(decimal Quantity, string? Date = null, string? Pharmacy = null, string? Note = null);

/// <summary>Stores a future scheduled dose so it can be acted on.</summary>
public record MaterializeRequest(Guid MedicineId, string Date, string Time);
