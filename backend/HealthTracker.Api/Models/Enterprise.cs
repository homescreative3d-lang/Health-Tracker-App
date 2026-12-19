namespace HealthTracker.Api.Models;

/// <summary>Roles a person can hold in an organisation.</summary>
public static class OrgRoles
{
    /// <summary>Everything, including deleting the organisation and managing owners.</summary>
    public const string Owner = "owner";
    /// <summary>Staff, patients and assignments.</summary>
    public const string Manager = "manager";
    /// <summary>Prescriptions and medicines for assigned patients.</summary>
    public const string Doctor = "doctor";
    /// <summary>Views and records doses for assigned patients.</summary>
    public const string Caregiver = "caregiver";

    /// <summary>Every staff role.</summary>
    public static readonly string[] All = [Owner, Manager, Doctor, Caregiver];
    /// <summary>Roles that see every patient of the organisation.</summary>
    public static readonly string[] SeesAllPatients = [Owner, Manager];
    /// <summary>Roles that can be assigned to a patient.</summary>
    public static readonly string[] Assignable = [Manager, Doctor, Caregiver];

    /// <summary>Display name of a role.</summary>
    public static string Label(string role) => role switch
    {
        Owner => "Owner",
        Manager => "Manager",
        Doctor => "Doctor",
        Caregiver => "Caregiver",
        _ => role
    };
}

/// <summary>An organisation using Tended Enterprise: a care home, clinic or home-care agency.</summary>
public class Organization
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary><c>care_home</c>, <c>clinic</c>, <c>hospital</c>, <c>home_care</c> or <c>other</c>.</summary>
    public string Kind { get; set; } = "care_home";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    /// <summary>Registration / licence number shown on exports.</summary>
    public string RegistrationNumber { get; set; } = "";
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>Soft delete by the owner; members and patients lose access.</summary>
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>A staff member of an organisation and their role.</summary>
public class OrgMember
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    /// <summary>See <see cref="OrgRoles"/>.</summary>
    public string Role { get; set; } = OrgRoles.Caregiver;
    /// <summary>Optional job title, e.g. "Night nurse".</summary>
    public string Title { get; set; } = "";
    /// <summary><c>active</c> or <c>removed</c>.</summary>
    public string Status { get; set; } = "active";
    public Guid AddedByUserId { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RemovedAt { get; set; }
}

/// <summary>Which staff member looks after which organisation patient, and as what.</summary>
public class PatientAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid PatientId { get; set; }
    public Guid UserId { get; set; }
    /// <summary><c>manager</c>, <c>doctor</c> or <c>caregiver</c>.</summary>
    public string Role { get; set; } = OrgRoles.Caregiver;
    public Guid AssignedByUserId { get; set; }
    public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>Set when the assignment ends (kept for the audit trail).</summary>
    public DateTimeOffset? RemovedAt { get; set; }
}

/// <summary>A message sent to support from the help panel (also emailed to the support inbox).</summary>
public class SupportTicket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    /// <summary>Reply-to address: the signed-in user's email, or the one they typed.</summary>
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Message { get; set; } = "";
    /// <summary>Page, app version and mode the user was in, to reproduce problems.</summary>
    public string ContextJson { get; set; } = "{}";
    /// <summary><c>emailed</c>, <c>email_failed</c> or <c>stored</c> (no SMTP configured).</summary>
    public string Status { get; set; } = "stored";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
