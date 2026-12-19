using HealthTracker.Api.Data;
using HealthTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Services;

/// <summary>
/// Answers "which patients may this user see and edit?".
/// </summary>
/// <remarks>
/// Rule: a user can access patients they own, plus patients owned by any approved member of a
/// family the user is an approved member of. This query was previously copy-pasted into six
/// controllers/services.
/// </remarks>
public interface IPatientAccessService
{
    /// <summary>
    /// Returns the ids of users whose patients <paramref name="userId"/> can access (always includes the user).
    /// </summary>
    /// <param name="userId">The signed-in user.</param>
    /// <param name="ct">Cancellation token.</param>
    Task<HashSet<Guid>> GetAccessibleOwnerIdsAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Returns whether the user can access a patient.
    /// </summary>
    /// <param name="userId">The signed-in user.</param>
    /// <param name="patientId">The patient.</param>
    /// <param name="ct">Cancellation token.</param>
    Task<bool> CanAccessPatientAsync(Guid userId, Guid patientId, CancellationToken ct = default);

    /// <summary>
    /// Loads a patient the user can access.
    /// </summary>
    /// <param name="userId">The signed-in user.</param>
    /// <param name="patientId">A specific patient, or <c>null</c> for the user's first own patient.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <exception cref="KeyNotFoundException">The patient doesn't exist (mapped to 404).</exception>
    /// <exception cref="UnauthorizedAccessException">The user can't access it (mapped to 403).</exception>
    Task<Patient> GetAccessiblePatientAsync(Guid userId, Guid? patientId, CancellationToken ct = default);

    /// <summary>
    /// Ids of every patient the user can see: patients of accessible owners plus patients the user
    /// is linked to as the patient themself (patient portal).
    /// </summary>
    Task<List<Guid>> GetAccessiblePatientIdsAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The caller's organisation role for an organisation patient (owner and manager for every
    /// patient; doctor and caregiver only when assigned), or null.
    /// </summary>
    Task<string?> OrgRoleForPatientAsync(Guid userId, Patient patient, CancellationToken ct = default);

    /// <summary>Whether the caller may do something to a patient (see <see cref="PatientPermission"/>).</summary>
    Task<bool> CanAsync(Guid userId, Guid patientId, PatientPermission permission, CancellationToken ct = default);
}

/// <summary>What a caller wants to do with a patient's data.</summary>
public enum PatientPermission
{
    /// <summary>See the patient, medicines and doses.</summary>
    View,
    /// <summary>Take, skip, undo or move a dose; record a refill.</summary>
    RecordDoses,
    /// <summary>Add, edit, pause, reschedule or delete medicines.</summary>
    EditPrescriptions,
    /// <summary>Add or change medical records (visits, reports).</summary>
    ManageRecords,
    /// <summary>Change the patient's details and portal access.</summary>
    EditPatient
}

/// <summary>
/// EF Core implementation of <see cref="IPatientAccessService"/>.
/// </summary>
/// <param name="db">Pooled database context.</param>
/// <summary>
/// Patient access: individual patients follow the owner and their approved family; organisation
/// patients follow organisation roles and assignments; a linked patient login can view its own record.
/// </summary>
public sealed class PatientAccessService(AppDbContext db) : IPatientAccessService
{
    public async Task<HashSet<Guid>> GetAccessibleOwnerIdsAsync(Guid userId, CancellationToken ct = default)
    {
        var ids = await db.FamilyMembers
            .Where(member => member.UserId == userId && member.Status == "approved")
            .Join(db.FamilyMembers.Where(other => other.Status == "approved"),
                member => member.FamilyId, other => other.FamilyId, (_, other) => other.UserId)
            .Distinct()
            .ToListAsync(ct);
        var set = ids.ToHashSet();
        set.Add(userId);
        return set;
    }

    public async Task<bool> CanAccessPatientAsync(Guid userId, Guid patientId, CancellationToken ct = default)
    {
        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == patientId, ct);
        return patient is not null && await HasAccessAsync(userId, patient, ct);
    }

    public async Task<Patient> GetAccessiblePatientAsync(Guid userId, Guid? patientId, CancellationToken ct = default)
    {
        if (!patientId.HasValue)
        {
            // FirstOrDefault (not Single): users commonly own several patients (self + cared-for),
            // and SingleOrDefault threw a 500 for them. Organisation records are never the default.
            return await db.Patients.Where(p => p.UserId == userId && p.OrganizationId == null).FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Patient not found.");
        }

        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == patientId.Value, ct)
            ?? throw new KeyNotFoundException("Patient not found.");
        return await HasAccessAsync(userId, patient, ct)
            ? patient
            : throw new UnauthorizedAccessException("You do not have access to this patient.");
    }

    public async Task<List<Guid>> GetAccessiblePatientIdsAsync(Guid userId, CancellationToken ct = default)
    {
        // The individual app's patient list: own and family patients, plus records the user is
        // linked to as the patient. Organisation staff reach organisation patients from the
        // Enterprise workspace instead.
        var owners = await GetAccessibleOwnerIdsAsync(userId, ct);
        return await db.Patients
            .Where(p => !p.IsArchived && ((p.OrganizationId == null && owners.Contains(p.UserId)) || p.LinkedUserId == userId))
            .Select(p => p.Id).ToListAsync(ct);
    }

    public async Task<string?> OrgRoleForPatientAsync(Guid userId, Patient patient, CancellationToken ct = default)
    {
        if (patient.OrganizationId is not Guid orgId)
            return null;
        var member = await db.OrgMembers
            .Where(m => m.OrganizationId == orgId && m.UserId == userId && m.Status == "active")
            .Join(db.Organizations.Where(o => !o.IsDeleted), m => m.OrganizationId, o => o.Id, (m, _) => m)
            .FirstOrDefaultAsync(ct);
        if (member is null)
            return null;
        if (OrgRoles.SeesAllPatients.Contains(member.Role))
            return member.Role;
        var assigned = await db.PatientAssignments.AnyAsync(a => a.PatientId == patient.Id && a.UserId == userId && a.RemovedAt == null, ct);
        return assigned ? member.Role : null;
    }

    public async Task<bool> CanAsync(Guid userId, Guid patientId, PatientPermission permission, CancellationToken ct = default)
    {
        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == patientId, ct);
        if (patient is null)
            return false;
        if (patient.OrganizationId is null)
            return await HasAccessAsync(userId, patient, ct) && (permission == PatientPermission.View || patient.LinkedUserId != userId
                || patient.UserId == userId || (permission == PatientPermission.RecordDoses && patient.CanMarkOwnDoses));
        var role = await OrgRoleForPatientAsync(userId, patient, ct);
        if (role is null)
            // The patient's own login: view, and record doses when the organisation allows it.
            return patient.LinkedUserId == userId && (permission == PatientPermission.View
                || (permission == PatientPermission.RecordDoses && patient.CanMarkOwnDoses));
        return RoleAllows(role, permission);
    }

    /// <summary>Organisation role permissions.</summary>
    public static bool RoleAllows(string role, PatientPermission permission) => role switch
    {
        OrgRoles.Owner or OrgRoles.Manager => true,
        OrgRoles.Doctor => permission is not PatientPermission.EditPatient,
        OrgRoles.Caregiver => permission is PatientPermission.View or PatientPermission.RecordDoses,
        _ => false
    };

    async Task<bool> HasAccessAsync(Guid userId, Patient patient, CancellationToken ct)
    {
        if (patient.LinkedUserId == userId)
            return true;
        if (patient.OrganizationId is not null)
            return !patient.IsArchived && await OrgRoleForPatientAsync(userId, patient, ct) is not null;
        return patient.UserId == userId || (await GetAccessibleOwnerIdsAsync(userId, ct)).Contains(patient.UserId);
    }
}
