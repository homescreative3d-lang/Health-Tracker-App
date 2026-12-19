using System.Text.Json;
using HealthTracker.Api.Contracts;
using HealthTracker.Api.Data;
using HealthTracker.Api.Domain;
using HealthTracker.Api.Models;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Controllers;

/// <summary>
/// Tended Enterprise: organisations, their staff (owner, manager, doctor, caregiver), their
/// patients and who looks after whom. Every change is written to the organisation's audit log.
/// </summary>
/// <remarks>
/// Only accounts with Enterprise access (every account that existed at launch) can create an
/// organisation. Staff and patients that an organisation adds get an account with a one-time
/// setup code unless they already have one. Medicines and doses of organisation patients use the
/// normal medicine and dose endpoints, where role permissions are enforced by <c>AccessGuard</c>.
/// </remarks>
[Authorize]
[Route("api/orgs")]
public class OrganizationsController(AppDbContext db, IPatientAccessService access, IPasswordHasher<AppUser> hasher, IEmailSender email, IConfiguration config) : ApiControllerBase
{
    static readonly string[] Kinds = ["care_home", "clinic", "hospital", "home_care", "other"];

    // ---------- Organisations ----------

    /// <summary>The caller's organisations and whether they may create one.</summary>
    [HttpGet]
    public async Task<IActionResult> Mine()
    {
        var u = await db.Users.FindAsync(CurrentUserId);
        var orgs = await db.OrgMembers.Where(m => m.UserId == CurrentUserId && m.Status == "active")
            .Join(db.Organizations.Where(o => !o.IsDeleted), m => m.OrganizationId, o => o.Id, (m, o) => new { o, m.Role })
            .ToListAsync();
        return Ok(new { canCreate = u?.EnterpriseAccess == true, organizations = orgs.Select(x => Map(x.o, x.Role)) });
    }

    /// <summary>Creates an organisation; the caller becomes its owner. Needs Enterprise access.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(OrganizationRequest r)
    {
        var u = await db.Users.FindAsync(CurrentUserId);
        if (u is null || !u.EnterpriseAccess)
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Your account doesn't have Enterprise access, so it can't create an organisation.", code = "forbidden" });
        if (Validate(r) is string problem)
            return BadRequestMessage(problem);
        var org = new Organization { CreatedByUserId = u.Id };
        Apply(org, r);
        db.Organizations.Add(org);
        db.OrgMembers.Add(new OrgMember { OrganizationId = org.Id, UserId = u.Id, Role = OrgRoles.Owner, AddedByUserId = u.Id, Title = "Owner" });
        Log(org.Id, "organization", org.Id, "org_created", $"{u.DisplayName} created {org.Name}");
        await db.SaveChangesAsync();
        return Ok(Map(org, OrgRoles.Owner));
    }

    /// <summary>One organisation with the caller's role.</summary>
    [HttpGet("{orgId:guid}")]
    public async Task<IActionResult> Get(Guid orgId)
    {
        var (org, me) = await Membership(orgId);
        return org is null ? NotFound(new { message = "Organisation not found.", code = "not_found" }) : Ok(Map(org, me!.Role));
    }

    /// <summary>Edits the organisation profile (owner or manager).</summary>
    [HttpPut("{orgId:guid}")]
    public async Task<IActionResult> Update(Guid orgId, OrganizationRequest r)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can change the organisation's details.");
        if (Validate(r) is string problem)
            return BadRequestMessage(problem);
        Apply(org, r);
        Log(org.Id, "organization", org.Id, "org_updated", $"{await Name(CurrentUserId)} edited the organisation details");
        await db.SaveChangesAsync();
        return Ok(Map(org, me.Role));
    }

    /// <summary>Deletes the organisation (owner only). Staff and patients lose access; records are kept.</summary>
    [HttpDelete("{orgId:guid}")]
    public async Task<IActionResult> Delete(Guid orgId)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (me!.Role != OrgRoles.Owner)
            return Denied("Only an owner can delete the organisation.");
        org.IsDeleted = true;
        org.DeletedAt = DateTimeOffset.UtcNow;
        Log(org.Id, "organization", org.Id, "org_deleted", $"{await Name(CurrentUserId)} deleted {org.Name}");
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Dashboard: patients, staff, today's doses across the caller's patients, and what needs attention.</summary>
    [HttpGet("{orgId:guid}/dashboard")]
    public async Task<IActionResult> Dashboard(Guid orgId)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        var patients = await VisiblePatients(org.Id, me!);
        var ids = patients.Select(p => p.Id).ToList();
        var members = await db.OrgMembers.Where(m => m.OrganizationId == org.Id && m.Status == "active").ToListAsync();
        var memberIds = members.Select(m => m.UserId).ToList();
        var pendingSetup = await db.Users.CountAsync(u => memberIds.Contains(u.Id) && u.MustSetPassword);
        var assigned = (await db.PatientAssignments.Where(a => a.OrganizationId == org.Id && a.RemovedAt == null).Select(a => a.PatientId).ToListAsync()).ToHashSet();

        var today = await Today(org);
        var doses = await db.DoseEvents.Where(d => ids.Contains(d.PatientId) && d.Date == today).ToListAsync();
        var meds = await db.Medicines.Where(m => ids.Contains(m.PatientId) && (m.EndedOn == null || m.EndedOn > today)).ToListAsync();
        var expected = meds.Where(m => DoseSchedule.Occurs(m, today)).Sum(m => DoseSchedule.TimesOn(m, today).Count);

        var attention = new List<OrgAttentionItem>();
        foreach (var g in doses.Where(d => d.Status == "missed").GroupBy(d => d.PatientId))
        {
            var p = patients.First(x => x.Id == g.Key);
            attention.Add(new("missed", $"{p.Name}: {g.Count()} missed today", "Check with the caregiver on duty.", p.Id));
        }
        foreach (var m in meds.Where(m => m.IsRecurring && m.SupplyCount <= m.RefillThreshold))
        {
            var p = patients.First(x => x.Id == m.PatientId);
            attention.Add(new("low_stock", $"{p.Name}: {m.Name} running low", $"{m.SupplyCount} doses left.", p.Id));
        }
        if (OrgRoles.SeesAllPatients.Contains(me.Role))
            foreach (var p in patients.Where(p => !assigned.Contains(p.Id)))
                attention.Add(new("unassigned", $"{p.Name} has no care team", "Assign a doctor and a caregiver.", p.Id));

        var recent = await db.AuditLogs.Where(a => a.OrganizationId == org.Id && (OrgRoles.SeesAllPatients.Contains(me.Role) || (a.PatientId != null && ids.Contains(a.PatientId.Value))))
            .OrderByDescending(a => a.At).Take(12).ToListAsync();
        return Ok(new OrgDashboardResponse(
            patients.Count,
            patients.Count(p => !assigned.Contains(p.Id)),
            OrgRoles.All.ToDictionary(r => r, r => members.Count(m => m.Role == r)),
            pendingSetup,
            Math.Max(expected, doses.Count),
            doses.Count(d => d.Status == "taken"),
            doses.Count(d => d.Status == "missed"),
            doses.Count(d => d.Status == "skipped"),
            attention.Take(20).ToList(),
            recent.Select(IAuditTrail.Map).ToList()));
    }

    // ---------- Staff (user management) ----------

    /// <summary>Staff members and their roles.</summary>
    [HttpGet("{orgId:guid}/members")]
    public async Task<IActionResult> Members(Guid orgId)
    {
        var (org, _) = await Membership(orgId);
        if (org is null)
            return NotFound();
        var rows = await db.OrgMembers.Where(m => m.OrganizationId == org.Id && m.Status == "active")
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { m, u }).ToListAsync();
        var counts = (await db.PatientAssignments.Where(a => a.OrganizationId == org.Id && a.RemovedAt == null).ToListAsync())
            .GroupBy(a => a.UserId).ToDictionary(g => g.Key, g => g.Count());
        return Ok(rows.OrderBy(x => Array.IndexOf(OrgRoles.All, x.m.Role)).ThenBy(x => x.u.DisplayName)
            .Select(x => new MemberResponse(x.m.Id, x.u.Id, x.u.DisplayName, AuthService.PublicEmail(x.u.Email), x.u.Phone, x.m.Role, x.m.Title, x.m.Status, x.u.MustSetPassword, counts.GetValueOrDefault(x.u.Id), x.m.AddedAt)));
    }

    /// <summary>
    /// Adds a staff member by email or Indian mobile number. Existing Tended accounts are added
    /// directly (no new sign-up); otherwise an account is created with a one-time setup code.
    /// Managers can add managers, doctors and caregivers; only owners can add owners.
    /// </summary>
    [HttpPost("{orgId:guid}/members")]
    public async Task<IActionResult> AddMember(Guid orgId, AddMemberRequest r)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can add staff.");
        if (!OrgRoles.All.Contains(r.Role))
            return BadRequestMessage("Choose a role: owner, manager, doctor or caregiver.");
        if (r.Role == OrgRoles.Owner && me.Role != OrgRoles.Owner)
            return Denied("Only an owner can add another owner.");
        var (user, created, code, problem) = await FindOrCreateAccount(org, r.Name, r.Email, r.Mobile);
        if (problem is not null)
            return BadRequestMessage(problem);
        var existing = await db.OrgMembers.FirstOrDefaultAsync(m => m.OrganizationId == org.Id && m.UserId == user!.Id);
        if (existing is { Status: "active" })
            return BadRequestMessage($"{user!.DisplayName} is already in {org.Name} as {OrgRoles.Label(existing.Role).ToLowerInvariant()}.");
        var member = existing ?? new OrgMember { OrganizationId = org.Id, UserId = user!.Id };
        member.Role = r.Role;
        member.Title = (r.Title ?? "").Trim();
        member.Status = "active";
        member.RemovedAt = null;
        member.AddedByUserId = CurrentUserId;
        member.AddedAt = DateTimeOffset.UtcNow;
        if (existing is null)
            db.OrgMembers.Add(member);
        db.Notifications.Add(new AppNotification
        {
            UserId = user!.Id, Type = "org_added", Title = $"You were added to {org.Name}",
            Message = $"{await Name(CurrentUserId)} added you as {OrgRoles.Label(r.Role).ToLowerInvariant()}. Open Tended Enterprise to see your patients.",
            DataJson = JsonSerializer.Serialize(new { organizationId = org.Id })
        });
        Log(org.Id, "member", user.Id, "member_added", $"{await Name(CurrentUserId)} added {user.DisplayName} as {OrgRoles.Label(r.Role).ToLowerInvariant()}");
        await db.SaveChangesAsync();
        var emailed = await SendWelcome(user, org, created ? code : null, OrgRoles.Label(r.Role).ToLowerInvariant());
        return Ok(new AccountCreatedResponse(member.Id, user.Id, created, code, created ? user.SetupCodeExpiresAt : null, emailed));
    }

    /// <summary>Changes a staff member's role or title. Owners can only be changed by owners; the last owner stays.</summary>
    [HttpPut("{orgId:guid}/members/{memberId:guid}")]
    public async Task<IActionResult> UpdateMember(Guid orgId, Guid memberId, UpdateMemberRequest r)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        var member = await db.OrgMembers.FirstOrDefaultAsync(m => m.Id == memberId && m.OrganizationId == org.Id && m.Status == "active");
        if (member is null)
            return NotFound();
        if (!OrgRoles.All.Contains(r.Role))
            return BadRequestMessage("Choose a role: owner, manager, doctor or caregiver.");
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can change roles.");
        if ((member.Role == OrgRoles.Owner || r.Role == OrgRoles.Owner) && me.Role != OrgRoles.Owner)
            return Denied("Only an owner can change who is an owner.");
        if (member.Role == OrgRoles.Owner && r.Role != OrgRoles.Owner && await OwnerCount(org.Id) <= 1)
            return BadRequestMessage("An organisation needs at least one owner. Make someone else an owner first.");
        var before = member.Role;
        member.Role = r.Role;
        member.Title = (r.Title ?? "").Trim();
        // Assignments follow the new role where it makes sense; a role that can't be assigned ends them.
        foreach (var a in await db.PatientAssignments.Where(a => a.OrganizationId == org.Id && a.UserId == member.UserId && a.RemovedAt == null).ToListAsync())
        {
            if (OrgRoles.Assignable.Contains(r.Role))
                a.Role = r.Role;
            else
                a.RemovedAt = DateTimeOffset.UtcNow;
        }
        if (before != r.Role)
            Log(org.Id, "member", member.UserId, "member_role_changed", $"{await Name(CurrentUserId)} changed {await Name(member.UserId)} from {OrgRoles.Label(before).ToLowerInvariant()} to {OrgRoles.Label(r.Role).ToLowerInvariant()}");
        await db.SaveChangesAsync();
        return Ok(new { member.Id, member.Role, member.Title });
    }

    /// <summary>Removes a staff member: their access and patient assignments end at once.</summary>
    [HttpDelete("{orgId:guid}/members/{memberId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid orgId, Guid memberId)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        var member = await db.OrgMembers.FirstOrDefaultAsync(m => m.Id == memberId && m.OrganizationId == org.Id && m.Status == "active");
        if (member is null)
            return NotFound();
        var self = member.UserId == CurrentUserId;
        if (!self && !OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can remove staff.");
        if (member.Role == OrgRoles.Owner && !self && me!.Role != OrgRoles.Owner)
            return Denied("Only an owner can remove an owner.");
        if (member.Role == OrgRoles.Owner && await OwnerCount(org.Id) <= 1)
            return BadRequestMessage("An organisation needs at least one owner. Make someone else an owner first.");
        member.Status = "removed";
        member.RemovedAt = DateTimeOffset.UtcNow;
        foreach (var a in await db.PatientAssignments.Where(a => a.OrganizationId == org.Id && a.UserId == member.UserId && a.RemovedAt == null).ToListAsync())
            a.RemovedAt = DateTimeOffset.UtcNow;
        Log(org.Id, "member", member.UserId, "member_removed", self ? $"{await Name(member.UserId)} left {org.Name}" : $"{await Name(CurrentUserId)} removed {await Name(member.UserId)}");
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>A new setup code for a staff member who hasn't signed in yet (the old one stops working).</summary>
    [HttpPost("{orgId:guid}/members/{memberId:guid}/setup-code")]
    public async Task<IActionResult> MemberSetupCode(Guid orgId, Guid memberId)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can issue setup codes.");
        var member = await db.OrgMembers.FirstOrDefaultAsync(m => m.Id == memberId && m.OrganizationId == org.Id && m.Status == "active");
        var user = member is null ? null : await db.Users.FindAsync(member.UserId);
        return await NewSetupCode(org, user);
    }

    // ---------- Patients ----------

    /// <summary>Patients the caller can see: all for owners and managers, assigned ones for doctors and caregivers.</summary>
    [HttpGet("{orgId:guid}/patients")]
    public async Task<IActionResult> Patients(Guid orgId)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        var patients = await VisiblePatients(org.Id, me!);
        return Ok(await MapPatients(org, patients, me!));
    }

    /// <summary>
    /// Adds a patient. A valid Indian mobile number or an email is required. With
    /// <c>CreateLogin</c>, the patient gets a read-only login: an existing account with that email
    /// or number is linked, otherwise one is created with a one-time setup code.
    /// </summary>
    [HttpPost("{orgId:guid}/patients")]
    public async Task<IActionResult> CreatePatient(Guid orgId, OrgPatientRequest r)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can add patients.");
        var (patient, problem) = await BuildPatient(new Patient { UserId = CurrentUserId, OrganizationId = org.Id }, r);
        if (problem is not null)
            return BadRequestMessage(problem);
        db.Patients.Add(patient!);
        Log(org.Id, "patient", patient!.Id, "patient_created", $"{await Name(CurrentUserId)} added patient {patient.Name}", patient.Id);
        string? code = null;
        var created = false;
        var emailed = false;
        AppUser? login = null;
        if (r.CreateLogin)
        {
            (login, created, code, problem) = await FindOrCreateAccount(org, patient.Name, r.Email, r.Mobile);
            if (problem is not null)
                return BadRequestMessage(problem);
            patient.LinkedUserId = login!.Id;
            db.Notifications.Add(new AppNotification
            {
                UserId = login.Id, Type = "patient_linked", Title = $"{org.Name} shared your care plan",
                Message = "You can see your medicines and doses (read-only). You can also start your own individual profile.",
                DataJson = JsonSerializer.Serialize(new { patientId = patient.Id, organizationId = org.Id })
            });
        }
        await db.SaveChangesAsync();
        if (login is not null)
            emailed = await SendWelcome(login, org, created ? code : null, null);
        return Ok(new { patient = (await MapPatients(org, [patient], me!)).Single(), login = login is null ? null : new AccountCreatedResponse(patient.Id, login.Id, created, code, created ? login.SetupCodeExpiresAt : null, emailed) });
    }

    /// <summary>One patient with care team; logs that the caller viewed it.</summary>
    [HttpGet("{orgId:guid}/patients/{patientId:guid}")]
    public async Task<IActionResult> GetPatient(Guid orgId, Guid patientId)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == patientId && p.OrganizationId == org.Id && !p.IsArchived);
        if (patient is null || await access.OrgRoleForPatientAsync(CurrentUserId, patient) is null)
            return NotFound(new { message = "Patient not found, or not assigned to you.", code = "not_found" });
        Log(org.Id, "patient", patient.Id, "viewed_patient", $"{await Name(CurrentUserId)} viewed {patient.Name}'s details", patient.Id);
        await db.SaveChangesAsync();
        return Ok((await MapPatients(org, [patient], me!)).Single());
    }

    /// <summary>Edits a patient's details (owner or manager); every change is audited.</summary>
    [HttpPut("{orgId:guid}/patients/{patientId:guid}")]
    public async Task<IActionResult> UpdatePatient(Guid orgId, Guid patientId, OrgPatientRequest r)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can change a patient's details.");
        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == patientId && p.OrganizationId == org.Id && !p.IsArchived);
        if (patient is null)
            return NotFound();
        var before = new { patient.Name, patient.Mobile, patient.Email, patient.Doctor, patient.Notes, patient.MedicalHistory, patient.ConditionsJson, Dob = patient.Dob?.ToString("yyyy-MM-dd") };
        var (_, problem) = await BuildPatient(patient, r);
        if (problem is not null)
            return BadRequestMessage(problem);
        var after = new { patient.Name, patient.Mobile, patient.Email, patient.Doctor, patient.Notes, patient.MedicalHistory, patient.ConditionsJson, Dob = patient.Dob?.ToString("yyyy-MM-dd") };
        var changed = before.GetType().GetProperties().Where(p => !Equals(p.GetValue(before), p.GetValue(after))).Select(p => p.Name).ToList();
        if (changed.Count > 0)
            Log(org.Id, "patient", patient.Id, "patient_updated", $"{await Name(CurrentUserId)} changed {patient.Name}'s {string.Join(", ", changed.Select(c => c.ToLowerInvariant()))}", patient.Id, new { before, after });
        await db.SaveChangesAsync();
        return Ok((await MapPatients(org, [patient], me)).Single());
    }

    /// <summary>Removes a patient from the organisation (archived: kept for the audit trail).</summary>
    [HttpDelete("{orgId:guid}/patients/{patientId:guid}")]
    public async Task<IActionResult> ArchivePatient(Guid orgId, Guid patientId)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can remove patients.");
        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == patientId && p.OrganizationId == org.Id && !p.IsArchived);
        if (patient is null)
            return NotFound();
        patient.IsArchived = true;
        foreach (var a in await db.PatientAssignments.Where(a => a.PatientId == patient.Id && a.RemovedAt == null).ToListAsync())
            a.RemovedAt = DateTimeOffset.UtcNow;
        Log(org.Id, "patient", patient.Id, "patient_archived", $"{await Name(CurrentUserId)} removed patient {patient.Name}", patient.Id);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Creates a read-only login for a patient, or a new setup code if they haven't signed in yet.</summary>
    [HttpPost("{orgId:guid}/patients/{patientId:guid}/login")]
    public async Task<IActionResult> PatientLogin(Guid orgId, Guid patientId)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can manage patient logins.");
        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == patientId && p.OrganizationId == org.Id && !p.IsArchived);
        if (patient is null)
            return NotFound();
        if (patient.LinkedUserId is Guid linked)
            return await NewSetupCode(org, await db.Users.FindAsync(linked));
        var (login, created, code, problem) = await FindOrCreateAccount(org, patient.Name, patient.Email, patient.Mobile);
        if (problem is not null)
            return BadRequestMessage(problem);
        patient.LinkedUserId = login!.Id;
        Log(org.Id, "patient", patient.Id, "patient_login_created", $"{await Name(CurrentUserId)} gave {patient.Name} a login", patient.Id);
        await db.SaveChangesAsync();
        var emailed = await SendWelcome(login, org, created ? code : null, null);
        return Ok(new AccountCreatedResponse(patient.Id, login.Id, created, code, created ? login.SetupCodeExpiresAt : null, emailed));
    }

    /// <summary>Assigns a manager, doctor or caregiver to a patient (owner or manager).</summary>
    [HttpPost("{orgId:guid}/patients/{patientId:guid}/assignments")]
    public async Task<IActionResult> Assign(Guid orgId, Guid patientId, AssignRequest r)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can assign staff.");
        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == patientId && p.OrganizationId == org.Id && !p.IsArchived);
        var member = await db.OrgMembers.FirstOrDefaultAsync(m => m.OrganizationId == org.Id && m.UserId == r.UserId && m.Status == "active");
        if (patient is null || member is null)
            return NotFound(new { message = "Patient or staff member not found.", code = "not_found" });
        var role = OrgRoles.Assignable.Contains(r.Role) ? r.Role : member.Role;
        if (!OrgRoles.Assignable.Contains(role))
            return BadRequestMessage("Owners already see every patient; assign a manager, doctor or caregiver.");
        if (await db.PatientAssignments.AnyAsync(a => a.PatientId == patient.Id && a.UserId == r.UserId && a.RemovedAt == null))
            return BadRequestMessage($"{await Name(r.UserId)} already looks after {patient.Name}.");
        var assignment = new PatientAssignment { OrganizationId = org.Id, PatientId = patient.Id, UserId = r.UserId, Role = role, AssignedByUserId = CurrentUserId };
        db.PatientAssignments.Add(assignment);
        db.Notifications.Add(new AppNotification
        {
            UserId = r.UserId, Type = "org_assigned", Title = $"New patient: {patient.Name}",
            Message = $"{await Name(CurrentUserId)} assigned you as {OrgRoles.Label(role).ToLowerInvariant()} for {patient.Name} at {org.Name}.",
            DataJson = JsonSerializer.Serialize(new { organizationId = org.Id, patientId = patient.Id })
        });
        Log(org.Id, "assignment", assignment.Id, "assigned", $"{await Name(CurrentUserId)} assigned {await Name(r.UserId)} as {OrgRoles.Label(role).ToLowerInvariant()} for {patient.Name}", patient.Id);
        await db.SaveChangesAsync();
        return Ok(new AssignmentResponse(assignment.Id, r.UserId, await Name(r.UserId), role, assignment.AssignedAt));
    }

    /// <summary>Ends an assignment; the staff member loses access to that patient at once.</summary>
    [HttpDelete("{orgId:guid}/patients/{patientId:guid}/assignments/{assignmentId:guid}")]
    public async Task<IActionResult> Unassign(Guid orgId, Guid patientId, Guid assignmentId)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
            return Denied("Only the owner or a manager can remove staff from a patient.");
        var a = await db.PatientAssignments.FirstOrDefaultAsync(x => x.Id == assignmentId && x.PatientId == patientId && x.OrganizationId == org.Id && x.RemovedAt == null);
        if (a is null)
            return NotFound();
        a.RemovedAt = DateTimeOffset.UtcNow;
        var patientName = await db.Patients.Where(p => p.Id == patientId).Select(p => p.Name).FirstOrDefaultAsync();
        Log(org.Id, "assignment", a.Id, "unassigned", $"{await Name(CurrentUserId)} removed {await Name(a.UserId)} from {patientName}'s care team", patientId);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// The organisation's audit log: every change and every view of patient records and
    /// prescriptions (owners and managers see all; others see their patients').
    /// </summary>
    [HttpGet("{orgId:guid}/activity")]
    public async Task<IActionResult> Activity(Guid orgId, [FromQuery] Guid? patientId = null, [FromQuery] string? kind = null, [FromQuery] int take = 100)
    {
        var (org, me) = await Membership(orgId);
        if (org is null)
            return NotFound();
        var q = db.AuditLogs.Where(a => a.OrganizationId == org.Id);
        if (!OrgRoles.SeesAllPatients.Contains(me!.Role))
        {
            var ids = (await VisiblePatients(org.Id, me)).Select(p => p.Id).ToList();
            q = q.Where(a => a.PatientId != null && ids.Contains(a.PatientId.Value));
        }
        if (patientId is Guid pid)
            q = q.Where(a => a.PatientId == pid);
        if (kind == "views")
            q = q.Where(a => a.Action.StartsWith("viewed"));
        else if (kind == "changes")
            q = q.Where(a => !a.Action.StartsWith("viewed"));
        var rows = await q.OrderByDescending(a => a.At).Take(Math.Clamp(take, 1, 500)).ToListAsync();
        return Ok(rows.Select(IAuditTrail.Map));
    }

    // ---------- Helpers ----------

    /// <summary>The organisation and the caller's active membership, or (null, null).</summary>
    async Task<(Organization? Org, OrgMember? Me)> Membership(Guid orgId)
    {
        var org = await db.Organizations.FirstOrDefaultAsync(o => o.Id == orgId && !o.IsDeleted);
        if (org is null)
            return (null, null);
        var me = await db.OrgMembers.FirstOrDefaultAsync(m => m.OrganizationId == orgId && m.UserId == CurrentUserId && m.Status == "active");
        return me is null ? (null, null) : (org, me);
    }

    /// <summary>Patients the member can see.</summary>
    async Task<List<Patient>> VisiblePatients(Guid orgId, OrgMember me)
    {
        if (OrgRoles.SeesAllPatients.Contains(me.Role))
            return await db.Patients.Where(p => p.OrganizationId == orgId && !p.IsArchived).OrderBy(p => p.Name).ToListAsync();
        var ids = await db.PatientAssignments.Where(a => a.OrganizationId == orgId && a.UserId == me.UserId && a.RemovedAt == null).Select(a => a.PatientId).ToListAsync();
        return await db.Patients.Where(p => ids.Contains(p.Id) && !p.IsArchived).OrderBy(p => p.Name).ToListAsync();
    }

    /// <summary>Maps patients with care team and today's numbers.</summary>
    async Task<List<OrgPatientResponse>> MapPatients(Organization org, List<Patient> patients, OrgMember me)
    {
        var ids = patients.Select(p => p.Id).ToList();
        var team = await db.PatientAssignments.Where(a => ids.Contains(a.PatientId) && a.RemovedAt == null)
            .Join(db.Users, a => a.UserId, u => u.Id, (a, u) => new { a, u.DisplayName }).ToListAsync();
        var today = await Today(org);
        var doses = await db.DoseEvents.Where(d => ids.Contains(d.PatientId) && d.Date == today).ToListAsync();
        var meds = await db.Medicines.Where(m => ids.Contains(m.PatientId) && (m.EndedOn == null || m.EndedOn > today)).ToListAsync();
        var loginIds = patients.Where(p => p.LinkedUserId != null).Select(p => p.LinkedUserId!.Value).ToList();
        var pending = (await db.Users.Where(u => loginIds.Contains(u.Id) && u.MustSetPassword).Select(u => u.Id).ToListAsync()).ToHashSet();
        return patients.Select(p =>
        {
            var pm = meds.Where(m => m.PatientId == p.Id).ToList();
            var expected = pm.Where(m => DoseSchedule.Occurs(m, today)).Sum(m => DoseSchedule.TimesOn(m, today).Count);
            var pd = doses.Where(d => d.PatientId == p.Id).ToList();
            var role = OrgRoles.SeesAllPatients.Contains(me.Role) ? me.Role : team.FirstOrDefault(t => t.a.PatientId == p.Id && t.a.UserId == me.UserId)?.a.Role ?? me.Role;
            return new OrgPatientResponse(p.Id, p.Name, p.Dob?.ToString("yyyy-MM-dd"), p.Mobile, p.Email,
                JsonSerializer.Deserialize<List<string>>(p.ConditionsJson) ?? [], p.Notes, p.Doctor, p.MedicalHistory,
                p.LinkedUserId != null, p.LinkedUserId is Guid l && pending.Contains(l), p.CanMarkOwnDoses,
                team.Where(t => t.a.PatientId == p.Id).Select(t => new AssignmentResponse(t.a.Id, t.a.UserId, t.DisplayName, t.a.Role, t.a.AssignedAt)).ToList(),
                pm.Count, Math.Max(expected, pd.Count), pd.Count(d => d.Status == "taken"), pd.Count(d => d.Status == "missed"),
                pm.Count(m => m.IsRecurring && m.SupplyCount <= m.RefillThreshold), role);
        }).ToList();
    }

    /// <summary>Validates and applies patient details. A valid Indian mobile number or an email is required.</summary>
    async Task<(Patient? Patient, string? Problem)> BuildPatient(Patient p, OrgPatientRequest r)
    {
        var name = (r.Name ?? "").Trim();
        if (name.Length < 2 || name.Length > 100)
            return (null, "Enter the patient's full name, for example Kamala Sharma.");
        var (mobile, mail, problem) = Contact(r.Email, r.Mobile);
        if (problem is not null)
            return (null, problem);
        DateOnly? dob = null;
        if (!string.IsNullOrWhiteSpace(r.Dob))
        {
            if (!DateOnly.TryParse(r.Dob, out var d) || d > DateOnly.FromDateTime(DateTime.UtcNow))
                return (null, "Enter a valid date of birth that isn't in the future.");
            dob = d;
        }
        p.Name = name;
        p.Dob = dob;
        p.Mobile = mobile;
        p.Email = mail;
        p.ConditionsJson = JsonSerializer.Serialize((r.Conditions ?? []).Select(c => c.Trim()).Where(c => c.Length > 0).Distinct().ToList());
        p.Notes = (r.Notes ?? "").Trim();
        p.Doctor = (r.Doctor ?? "").Trim();
        p.MedicalHistory = (r.MedicalHistory ?? "").Trim();
        p.Relationship = r.Relationship;
        p.CanMarkOwnDoses = r.CanMarkOwnDoses;
        await Task.CompletedTask;
        return (p, null);
    }

    /// <summary>Checks that at least one of a valid Indian mobile number or an email is given.</summary>
    static (string Mobile, string Email, string? Problem) Contact(string? email, string? mobile)
    {
        var mail = (email ?? "").Trim().ToLowerInvariant();
        if (mail.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(mail, @"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$"))
            return ("", "", "Enter a full email address, for example name@example.com.");
        var phone = "";
        if (!string.IsNullOrWhiteSpace(mobile))
        {
            phone = PhoneNumber.TryNormalizeIndian(mobile) ?? "";
            if (!PhoneNumber.IsIndianMobile(phone))
                return ("", "", "Enter a valid Indian mobile number: 10 digits starting with 6, 7, 8 or 9.");
        }
        if (mail.Length == 0 && phone.Length == 0)
            return ("", "", "Enter a mobile number or an email address. One of them is needed to sign in.");
        return (phone, mail, null);
    }

    /// <summary>
    /// Finds an existing account by email or mobile (never a new sign-up), or creates one that
    /// must set its password with a one-time setup code. Created accounts don't get Enterprise access.
    /// </summary>
    async Task<(AppUser? User, bool Created, string? Code, string? Problem)> FindOrCreateAccount(Organization org, string name, string? email, string? mobile)
    {
        var (phone, mail, problem) = Contact(email, mobile);
        if (problem is not null)
            return (null, false, null, problem);
        AppUser? user = null;
        if (mail.Length > 0)
            user = await db.Users.FirstOrDefaultAsync(u => u.Email == mail);
        if (user is null && phone.Length > 0)
        {
            var matches = await db.Users.Where(u => u.Phone == phone && !u.IsDeleted).Take(2).ToListAsync();
            if (matches.Count > 1)
                return (null, false, null, "More than one Tended account uses this mobile number. Add the person by email instead.");
            user = matches.FirstOrDefault();
        }
        if (user is { IsDeleted: true })
            return (null, false, null, "This person closed their Tended account. They need to sign up again before they can be added.");
        if (user is not null)
            return (user, false, null, null);
        var cleanName = (name ?? "").Trim();
        if (cleanName.Length < 2)
            return (null, false, null, "Enter the person's full name.");
        var code = SetupCodes.NewCode();
        user = new AppUser
        {
            Email = mail.Length > 0 ? mail : SetupCodes.PlaceholderEmail(phone),
            Phone = phone,
            DisplayName = cleanName,
            MustSetPassword = true,
            CreatedByOrganizationId = org.Id,
            SetupCodeHash = SetupCodes.Hash(code),
            SetupCodeExpiresAt = DateTimeOffset.UtcNow.Add(SetupCodes.Lifetime),
            EnterpriseAccess = false
        };
        // Unusable random password until the person sets their own with the setup code.
        user.PasswordHash = hasher.HashPassword(user, Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
        db.Users.Add(user);
        return (user, true, code, null);
    }

    /// <summary>Issues a new setup code for an account that hasn't set its password yet.</summary>
    async Task<IActionResult> NewSetupCode(Organization org, AppUser? user)
    {
        if (user is null)
            return NotFound();
        if (!user.MustSetPassword || user.CreatedByOrganizationId != org.Id)
            return BadRequestMessage($"{user.DisplayName} already signs in with their own password. They can use \"Forgot password\" if needed.");
        var code = SetupCodes.NewCode();
        user.SetupCodeHash = SetupCodes.Hash(code);
        user.SetupCodeExpiresAt = DateTimeOffset.UtcNow.Add(SetupCodes.Lifetime);
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        Log(org.Id, "member", user.Id, "setup_code_issued", $"{await Name(CurrentUserId)} issued a new setup code for {user.DisplayName}");
        await db.SaveChangesAsync();
        var emailed = await SendWelcome(user, org, code, null);
        return Ok(new AccountCreatedResponse(user.Id, user.Id, true, code, user.SetupCodeExpiresAt, emailed));
    }

    /// <summary>Emails sign-in instructions (and the setup code for new accounts) when the person has an email.</summary>
    async Task<bool> SendWelcome(AppUser user, Organization org, string? code, string? role)
    {
        if (SetupCodes.IsPlaceholderEmail(user.Email))
            return false;
        var site = (config["Frontend:Url"] ?? "https://healthsteady.netlify.app").TrimEnd('/');
        var what = role is null ? "shared your care plan with you" : $"added you as {role}";
        var body = code is null
            ? $"Hello {user.DisplayName},\n\n{org.Name} {what} on Tended.\nSign in with your existing Tended account at {site}/#/enterprise\n\n— Tended"
            : $"Hello {user.DisplayName},\n\n{org.Name} {what} on Tended.\n\nTo sign in the first time, open {site}/#/enterprise, choose \"First time? Use a setup code\", and enter:\n  Email: {user.Email}\n  Setup code: {code}\n\nThe code works once and expires in 14 days. You'll then choose your own password.\n\n— Tended";
        return await email.SendAsync(user.Email, $"{org.Name} added you on Tended", body);
    }

    async Task<int> OwnerCount(Guid orgId) => await db.OrgMembers.CountAsync(m => m.OrganizationId == orgId && m.Role == OrgRoles.Owner && m.Status == "active");

    async Task<string> Name(Guid userId) =>
        db.Users.Local.FirstOrDefault(u => u.Id == userId)?.DisplayName
        ?? await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstOrDefaultAsync() ?? "Someone";

    /// <summary>"Today" in the organisation owner's time zone (the caller's, which staff share in practice).</summary>
    async Task<DateOnly> Today(Organization org)
    {
        var tz = await db.Users.Where(u => u.Id == CurrentUserId).Select(u => u.TimeZoneId).FirstOrDefaultAsync();
        return DoseSchedule.LocalToday(DoseSchedule.ResolveTimeZone(tz));
    }

    /// <summary>Adds an organisation audit entry (saved by the caller).</summary>
    void Log(Guid orgId, string entityType, Guid entityId, string action, string summary, Guid? patientId = null, object? details = null)
    {
        var actor = db.Users.Local.FirstOrDefault(u => u.Id == CurrentUserId)?.DisplayName
            ?? db.Users.Where(u => u.Id == CurrentUserId).Select(u => u.DisplayName).FirstOrDefault() ?? "Someone";
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = CurrentUserId,
            ActorName = actor,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            Summary = summary,
            PatientId = patientId,
            OrganizationId = orgId,
            DetailsJson = details is null ? "{}" : JsonSerializer.Serialize(details)
        });
    }

    ObjectResult Denied(string message) => StatusCode(StatusCodes.Status403Forbidden, new { message, code = "forbidden" });

    static string? Validate(OrganizationRequest r)
    {
        if ((r.Name ?? "").Trim().Length < 2 || r.Name!.Trim().Length > 120)
            return "Enter the organisation's name, for example Sunrise Care Home.";
        if (!Kinds.Contains(r.Kind))
            return "Choose what kind of organisation this is.";
        if (!string.IsNullOrWhiteSpace(r.Email) && !System.Text.RegularExpressions.Regex.IsMatch(r.Email.Trim(), @"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$"))
            return "Enter a full email address, for example office@example.com.";
        if (!string.IsNullOrWhiteSpace(r.Phone) && PhoneNumber.TryNormalizeIndian(r.Phone) is null)
            return "Enter a valid phone number with its country code, for example +91 80 4123 4567.";
        return null;
    }

    static void Apply(Organization o, OrganizationRequest r)
    {
        o.Name = r.Name.Trim();
        o.Kind = r.Kind;
        o.Phone = string.IsNullOrWhiteSpace(r.Phone) ? "" : PhoneNumber.TryNormalizeIndian(r.Phone) ?? "";
        o.Email = (r.Email ?? "").Trim().ToLowerInvariant();
        o.Address = (r.Address ?? "").Trim();
        o.City = (r.City ?? "").Trim();
        o.State = (r.State ?? "").Trim();
        o.RegistrationNumber = (r.RegistrationNumber ?? "").Trim();
    }

    static OrganizationResponse Map(Organization o, string role) =>
        new(o.Id, o.Name, o.Kind, o.Phone, o.Email, o.Address, o.City, o.State, o.RegistrationNumber, role, o.CreatedAt);
}
