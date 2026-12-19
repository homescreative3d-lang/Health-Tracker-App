namespace HealthTracker.Api.Contracts;

/// <summary>Organisation details for creating or editing.</summary>
public record OrganizationRequest(string Name, string Kind = "care_home", string Phone = "", string Email = "", string Address = "", string City = "", string State = "", string RegistrationNumber = "");

/// <summary>An organisation as the API returns it, with the caller's role.</summary>
public record OrganizationResponse(Guid Id, string Name, string Kind, string Phone, string Email, string Address, string City, string State, string RegistrationNumber, string MyRole, DateTimeOffset CreatedAt);

/// <summary>
/// Adds a staff member. An existing Tended account (matched by email or mobile) is added
/// directly; otherwise an account is created and a one-time setup code is returned.
/// </summary>
public record AddMemberRequest(string Name, string? Email, string? Mobile, string Role, string Title = "");

/// <summary>Changes a staff member's role or title.</summary>
public record UpdateMemberRequest(string Role, string Title = "");

/// <summary>A staff member.</summary>
public record MemberResponse(Guid Id, Guid UserId, string Name, string Email, string Phone, string Role, string Title, string Status, bool PendingSetup, int AssignedPatients, DateTimeOffset AddedAt);

/// <summary>Result of adding a person: the account, and the setup code when one was created (shown once).</summary>
public record AccountCreatedResponse(Guid Id, Guid UserId, bool NewAccount, string? SetupCode, DateTimeOffset? SetupCodeExpiresAt, bool InviteEmailed);

/// <summary>
/// Creates or edits an organisation patient. A valid Indian mobile number or an email is
/// required; with <c>CreateLogin</c> the patient gets a read-only login.
/// </summary>
public record OrgPatientRequest(string Name, string? Dob, string? Mobile, string? Email, List<string>? Conditions, string Notes = "", string Doctor = "", string MedicalHistory = "", string? Relationship = null, bool CreateLogin = true, bool CanMarkOwnDoses = false);

/// <summary>A staff member looking after a patient.</summary>
public record AssignmentResponse(Guid Id, Guid UserId, string Name, string Role, DateTimeOffset AssignedAt);

/// <summary>An organisation patient with care team and today's dose summary.</summary>
public record OrgPatientResponse(Guid Id, string Name, string? Dob, string Mobile, string Email, List<string> Conditions, string Notes, string Doctor, string MedicalHistory,
    bool HasLogin, bool LoginPendingSetup, bool CanMarkOwnDoses, List<AssignmentResponse> CareTeam, int MedicineCount, int DueToday, int TakenToday, int MissedToday, int LowStock, string MyRole);

/// <summary>Assigns a staff member to a patient.</summary>
public record AssignRequest(Guid UserId, string Role);

/// <summary>Organisation dashboard numbers.</summary>
public record OrgDashboardResponse(int Patients, int UnassignedPatients, Dictionary<string, int> StaffByRole, int PendingSetup, int DosesToday, int TakenToday, int MissedToday, int SkippedToday,
    List<OrgAttentionItem> NeedsAttention, List<AuditEntryResponse> RecentActivity);

/// <summary>Something on the dashboard that needs action.</summary>
public record OrgAttentionItem(string Kind, string Title, string Detail, Guid? PatientId);

/// <summary>A message to support.</summary>
public record SupportEmailRequest(string Subject, string Message, string? Email = null, string? Name = null, string? Page = null, string? AppVersion = null, string? Mode = null);

/// <summary>A question for the help assistant, with the recent conversation.</summary>
public record HelpAskRequest(string Question, List<HelpTurn>? History = null, string? Mode = null);

/// <summary>One turn of the help conversation.</summary>
public record HelpTurn(string Role, string Text);

/// <summary>The help assistant's answer; <c>SuggestSupport</c> when it couldn't answer from the guide.</summary>
public record HelpAnswerResponse(string Answer, bool SuggestSupport, bool AiAvailable);
