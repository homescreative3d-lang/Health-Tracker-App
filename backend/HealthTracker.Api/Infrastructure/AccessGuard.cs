using System.Security.Claims;
using HealthTracker.Api.Data;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace HealthTracker.Api.Infrastructure;

/// <summary>
/// Global request guard (runs before every controller action) enforcing three server-side rules:
/// <list type="number">
/// <item><b>Closed accounts</b>: soft-deleted users' tokens stop working immediately (401).</item>
/// <item><b>Feature flags</b>: endpoints marked <see cref="RequiresFeatureAttribute"/> are refused (403)
/// when the feature is off for the caller.</item>
/// <item><b>Patient portal</b>: users linked to a patient record are read-only. Allowed writes:
/// sign-in/password, notifications, their own account profile/deletion, and marking their own doses
/// taken/skipped/undone when the caregiver enabled it.</item>
/// </list>
/// </summary>
public sealed class AccessGuard(AppDbContext db, IFeatureFlags features, IPatientAccessService access, IMemoryCache cache) : IAsyncActionFilter
{
    /// <summary>Path prefixes a linked (read-only) patient may still write to.</summary>
    private static readonly string[] PatientWritable =
    [
        "/api/auth", "/api/password", "/api/notifications", "/api/family/notifications", "/api/account", "/api/support"
    ];

    /// <summary>Applies the rules, short-circuiting with a JSON error when a rule fails.</summary>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (!Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await next();
            return;
        }

        var user = await db.Users.Where(u => u.Id == userId).Select(u => new { u.IsDeleted, u.SessionsValidFrom }).FirstOrDefaultAsync();
        if (user is null || user.IsDeleted)
        {
            context.Result = new UnauthorizedObjectResult(new { message = "This account was closed. Sign up again with the same email to reactivate it." });
            return;
        }

        if (user.SessionsValidFrom is { } from
            && !(long.TryParse(http.User.FindFirstValue("iat"), out var issued) && issued >= from.ToUnixTimeSeconds()))
        {
            context.Result = new UnauthorizedObjectResult(new { message = "Your password was changed. Please sign in again." });
            return;
        }

        foreach (var required in context.ActionDescriptor.EndpointMetadata.OfType<RequiresFeatureAttribute>())
        {
            if (!await features.IsEnabledAsync(required.Key, userId))
            {
                context.Result = new ObjectResult(new { message = "This feature is turned off for your account.", feature = required.Key }) { StatusCode = StatusCodes.Status403Forbidden };
                return;
            }
        }

        var method = http.Request.Method;
        var isWrite = !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method));
        var target = await ResolveTargetAsync(http);

        // Organisation patients: every write is checked against the caller's role there
        // (owner/manager everything; doctor prescriptions and records; caregiver doses only).
        if (target is { Patient.OrganizationId: not null } && isWrite)
        {
            if (!await access.CanAsync(userId, target.Value.Patient.Id, target.Value.Permission))
            {
                context.Result = new ObjectResult(new
                {
                    message = DeniedMessage(target.Value.Permission),
                    code = "forbidden",
                    readOnly = true
                }) { StatusCode = StatusCodes.Status403Forbidden };
                return;
            }
        }
        else if (isWrite && await db.Patients.AnyAsync(p => p.LinkedUserId == userId))
        {
            // Linked patient logins (portal or organisation-created) are view-only. Once the user
            // starts their own individual profile, only the linked records stay read-only.
            var individual = await db.Users.Where(u => u.Id == userId).Select(u => u.IndividualProfile).FirstOrDefaultAsync();
            var blocked = individual
                ? target is { } t && t.Patient.LinkedUserId == userId && !await access.CanAsync(userId, t.Patient.Id, t.Permission)
                : !await PatientMayWrite(http, userId);
            if (blocked)
            {
                context.Result = new ObjectResult(new
                {
                    message = "This record is view-only for you. Ask your caregiver or care team to make changes.",
                    code = "forbidden",
                    readOnly = true
                }) { StatusCode = StatusCodes.Status403Forbidden };
                return;
            }
        }

        // Organisation records: log who viewed prescriptions and medical records (BE-11).
        if (!isWrite && target is { Patient.OrganizationId: Guid orgId } view && view.ViewKind is string kind)
            await RecordViewAsync(userId, orgId, view.Patient, kind);

        await next();
    }

    /// <summary>The patient a request acts on, what it does, and what it views (for the audit log).</summary>
    private readonly record struct Target(Models.Patient Patient, PatientPermission Permission, string? ViewKind);

    /// <summary>
    /// Finds the patient a request targets from its route (patient, medicine, dose or record id)
    /// so role rules apply to every endpoint without each controller repeating them.
    /// </summary>
    private async Task<Target?> ResolveTargetAsync(HttpContext http)
    {
        var parts = (http.Request.Path.Value ?? "").ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts[0] != "api")
            return null;
        Guid? patientId = null;
        PatientPermission permission = PatientPermission.View;
        string? viewKind = null;
        Guid Id(int i) => parts.Length > i && Guid.TryParse(parts[i], out var g) ? g : Guid.Empty;
        Guid? QueryPatient() => Guid.TryParse(http.Request.Query["patientId"], out var g) ? g : null;
        switch (parts[1])
        {
            case "medicines":
                permission = PatientPermission.EditPrescriptions;
                if (parts.Length == 2)
                {
                    patientId = QueryPatient();
                    viewKind = "viewed_prescriptions";
                }
                else if (Id(2) is var mid && mid != Guid.Empty)
                    patientId = await db.Medicines.Where(m => m.Id == mid).Select(m => (Guid?)m.PatientId).FirstOrDefaultAsync();
                break;
            case "medicine-actions" when Id(2) is var aid && aid != Guid.Empty:
                permission = parts.Length > 3 && parts[3] == "refill" ? PatientPermission.RecordDoses : PatientPermission.EditPrescriptions;
                patientId = await db.Medicines.Where(m => m.Id == aid).Select(m => (Guid?)m.PatientId).FirstOrDefaultAsync();
                break;
            case "doses" when Id(2) is var did && did != Guid.Empty:
                permission = PatientPermission.RecordDoses;
                patientId = await db.DoseEvents.Where(d => d.Id == did).Select(d => (Guid?)d.PatientId).FirstOrDefaultAsync();
                break;
            case "patient" when Id(2) is var pid && pid != Guid.Empty:
                permission = PatientPermission.EditPatient;
                patientId = pid;
                break;
            case "patients" when Id(2) is var rid && rid != Guid.Empty:
                permission = PatientPermission.ManageRecords;
                patientId = rid;
                if (parts.Length == 4 && parts[3] == "medical-records")
                    viewKind = "viewed_records";
                break;
        }
        if (patientId is not Guid id)
            return null;
        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == id);
        return patient is null ? null : new Target(patient, permission, viewKind);
    }

    /// <summary>Records a view of an organisation patient's data, at most once per 10 minutes per person.</summary>
    private async Task RecordViewAsync(Guid userId, Guid orgId, Models.Patient patient, string kind)
    {
        var key = $"view:{userId}:{patient.Id}:{kind}";
        if (cache.TryGetValue(key, out _))
            return;
        cache.Set(key, true, TimeSpan.FromMinutes(10));
        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstOrDefaultAsync() ?? "Someone";
        db.AuditLogs.Add(new Models.AuditLog
        {
            ActorUserId = userId,
            ActorName = name,
            EntityType = "patient",
            EntityId = patient.Id,
            PatientId = patient.Id,
            OrganizationId = orgId,
            Action = kind,
            Summary = kind == "viewed_records" ? $"{name} viewed {patient.Name}'s medical records" : $"{name} viewed {patient.Name}'s prescriptions"
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Why a role can't do something, in words.</summary>
    private static string DeniedMessage(PatientPermission permission) => permission switch
    {
        PatientPermission.EditPrescriptions => "Only the patient's doctor or a manager can change prescriptions.",
        PatientPermission.ManageRecords => "Only the patient's doctor or a manager can change medical records.",
        PatientPermission.EditPatient => "Only a manager or the owner can change this patient's details.",
        PatientPermission.RecordDoses => "You're not assigned to this patient, so you can't record their doses.",
        _ => "You don't have access to this patient."
    };

    private async Task<bool> PatientMayWrite(HttpContext http, Guid userId)
    {
        var path = (http.Request.Path.Value ?? "").ToLowerInvariant();
        if (PatientWritable.Any(p => path.StartsWith(p)))
            return true;
        // /api/doses/{id}/taken|skip|undo on their own record, when the caregiver allows it.
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 4 && parts[1] == "doses" && parts[3] is "taken" or "skip" or "undo" && Guid.TryParse(parts[2], out var doseId))
        {
            return await db.DoseEvents.Where(d => d.Id == doseId)
                .Join(db.Patients, d => d.PatientId, p => p.Id, (d, p) => p)
                .AnyAsync(p => p.LinkedUserId == userId && p.CanMarkOwnDoses);
        }

        return false;
    }
}
