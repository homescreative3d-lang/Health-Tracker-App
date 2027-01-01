using System.Security.Claims;
using HealthTracker.Api.Contracts;
using HealthTracker.Api.Controllers;
using HealthTracker.Api.Data;
using HealthTracker.Api.Domain;
using HealthTracker.Api.Models;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace HealthTracker.Tests;

/// <summary>Enterprise: organisations, roles, accounts made by organisations, sign-in and help.</summary>
public class EnterpriseTests
{
    private sealed class NoEmail : IEmailSender
    {
        public List<(string To, string Subject, string Body, string? ReplyTo)> Sent { get; } = [];
        public bool IsConfigured => true;
        public Task<bool> SendAsync(string to, string subject, string body, string? replyTo = null, CancellationToken ct = default)
        {
            Sent.Add((to, subject, body, replyTo));
            return Task.FromResult(true);
        }
    }

    private sealed class NoPush : IPushNotificationService
    {
        public Task<bool> SendToUsersAsync(IEnumerable<Guid> userIds, string title, string body, string type, Guid? doseId = null, CancellationToken ct = default, string? medicineForm = null) => Task.FromResult(false);
        public Task<PushTestResult> SendTestAsync(Guid userId, CancellationToken ct = default) => Task.FromResult(new PushTestResult(true, 0, 0, 0, null, null));
    }

    private static readonly IConfiguration Config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Jwt:Key"] = "test-key-test-key-test-key-test-key-1234",
        ["Support:Email"] = "support@tended.test"
    }).Build();

    private static AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static ControllerContext As(AppUser u) => new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, u.Id.ToString())], "test")) }
    };

    private static OrganizationsController Orgs(AppDbContext db, AppUser as_, NoEmail? mail = null) =>
        new(db, new PatientAccessService(db), new PasswordHasher<AppUser>(), mail ?? new NoEmail(), Config) { ControllerContext = As(as_) };

    private static AuthService Auth(AppDbContext db) =>
        new(db, new PasswordHasher<AppUser>(), new TokenService(Config), new StubStorage(), new PatientLinker(db, new NoPush()), new StubCodes(db), new NoGoogle());

    /// <summary>Accepts any code; <see cref="SignInTests"/> covers the real one.</summary>
    private sealed class StubCodes(AppDbContext db) : IEmailCodes
    {
        public bool CanSend => true;
        public async Task<EmailCodeSentResponse> SendAsync(EmailCode pending, CancellationToken ct = default)
        {
            db.EmailCodes.Add(pending);
            await db.SaveChangesAsync(ct);
            return new(pending.Id, pending.Email, 15);
        }
        public Task<EmailCodeSentResponse> ResendAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public async Task<EmailCode> RedeemAsync(Guid id, string code, CancellationToken ct = default) => (await db.EmailCodes.FindAsync([id], ct))!;
    }

    private sealed class NoGoogle : IGoogleTokenVerifier
    {
        public string? ClientId => null;
        public Task<GoogleIdentity> VerifyAsync(string credential, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class StubStorage : INeonObjectStorage
    {
        public bool IsConfigured => true;
        public Task<string> PutDataUrlAsync(string bucket, string key, string dataUrl, CancellationToken ct = default) => Task.FromResult(key);
        public Task<(string Key, string MimeType, long Size)> PutFileDataUrlAsync(string bucket, string key, string mimeType, string dataUrl, CancellationToken ct = default) => Task.FromResult((key, mimeType, 1L));
        public Task DeleteAsync(string bucket, string key, CancellationToken ct = default) => Task.CompletedTask;
        public string GetReadUrl(string bucket, string key) => key;
        public Task<(Stream Content, string ContentType, long Length)?> OpenReadAsync(string bucket, string key, CancellationToken ct = default) => Task.FromResult<(Stream, string, long)?>(null);
    }

    private static AppUser User(AppDbContext db, string email, bool enterprise = true, string phone = "")
    {
        var u = new AppUser { Email = email, DisplayName = email.Split('@')[0], EnterpriseAccess = enterprise, Phone = phone };
        u.PasswordHash = new PasswordHasher<AppUser>().HashPassword(u, "password123");
        db.Users.Add(u);
        db.SaveChanges();
        return u;
    }

    private static T Value<T>(IActionResult r) => (T)Assert.IsType<OkObjectResult>(r).Value!;

    private static async Task<OrganizationResponse> NewOrg(AppDbContext db, AppUser owner) =>
        Value<OrganizationResponse>(await Orgs(db, owner).Create(new OrganizationRequest("Sunrise Care Home")));

    [Fact]
    public async Task NewSignUpsNeverGetEnterpriseAccess()
    {
        var db = NewDb();
        var auth = Auth(db);
        var sent = await auth.Register(new RegisterRequest("new@example.com", "password123", "New Person", ConfirmEmail: true));
        var res = await auth.ConfirmEmail(new ConfirmEmailRequest(sent.ConfirmationId, ""));
        Assert.False(res.User.EnterpriseAccess);
        Assert.False(db.Users.Single().EnterpriseAccess);
    }

    [Fact]
    public async Task OnlyEnterpriseAccountsCanCreateAnOrganisation()
    {
        var db = NewDb();
        var plain = User(db, "plain@example.com", enterprise: false);
        var r = await Orgs(db, plain).Create(new OrganizationRequest("Sunrise Care Home"));
        Assert.Equal(403, Assert.IsType<ObjectResult>(r).StatusCode);

        var owner = User(db, "owner@example.com");
        var org = await NewOrg(db, owner);
        Assert.Equal(OrgRoles.Owner, org.MyRole);
        Assert.Single(db.OrgMembers.Where(m => m.UserId == owner.Id && m.Role == OrgRoles.Owner).ToList());
        Assert.Contains(db.AuditLogs.ToList(), a => a.Action == "org_created" && a.OrganizationId == org.Id);
    }

    [Fact]
    public async Task AddingStaffCreatesAnAccountWithASetupCodeThatSetsThePassword()
    {
        var db = NewDb();
        var owner = User(db, "owner@example.com");
        var org = await NewOrg(db, owner);
        var mail = new NoEmail();
        var added = Value<AccountCreatedResponse>(await Orgs(db, owner, mail).AddMember(org.Id, new AddMemberRequest("Nurse Asha", null, "98450 12345", OrgRoles.Caregiver)));
        Assert.True(added.NewAccount);
        Assert.NotNull(added.SetupCode);
        var nurse = db.Users.Single(u => u.Id == added.UserId);
        Assert.True(nurse.MustSetPassword);
        Assert.False(nurse.EnterpriseAccess);
        Assert.Equal("+919845012345", nurse.Phone);
        Assert.DoesNotContain(added.SetupCode!, nurse.SetupCodeHash!); // stored hashed only
        Assert.Empty(mail.Sent); // mobile only: nothing to email

        var auth = Auth(db);
        await Assert.ThrowsAsync<SetupRequiredException>(() => auth.Login(new LoginRequest("9845012345", "anything")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => auth.FirstLogin(new FirstLoginRequest("9845012345", "WRNG-CODE", "newpassword1")));
        var signedIn = await auth.FirstLogin(new FirstLoginRequest("9845012345", added.SetupCode!.ToLowerInvariant(), "newpassword1"));
        Assert.Equal("", signedIn.User.Email); // placeholder email never shown
        Assert.Contains(signedIn.User.Organizations!, o => o.Id == org.Id && o.Role == OrgRoles.Caregiver);
        Assert.NotNull(await auth.Login(new LoginRequest("+91 98450 12345", "newpassword1")));
    }

    [Fact]
    public async Task ExistingAccountsAreAddedWithoutANewSignUp()
    {
        var db = NewDb();
        var owner = User(db, "owner@example.com");
        var doctor = User(db, "doc@example.com", enterprise: false);
        var org = await NewOrg(db, owner);
        var added = Value<AccountCreatedResponse>(await Orgs(db, owner).AddMember(org.Id, new AddMemberRequest("Dr Rao", "DOC@example.com", null, OrgRoles.Doctor)));
        Assert.False(added.NewAccount);
        Assert.Null(added.SetupCode);
        Assert.Equal(doctor.Id, added.UserId);
        Assert.Equal(2, db.Users.Count());
    }

    [Fact]
    public async Task OrgPatientsNeedAnIndianMobileOrAnEmail()
    {
        var db = NewDb();
        var owner = User(db, "owner@example.com");
        var org = await NewOrg(db, owner);
        var orgs = Orgs(db, owner);
        Assert.IsType<BadRequestObjectResult>(await orgs.CreatePatient(org.Id, new OrgPatientRequest("Appa", null, null, null, [])));
        Assert.IsType<BadRequestObjectResult>(await orgs.CreatePatient(org.Id, new OrgPatientRequest("Appa", null, "12345", null, [])));
        Assert.IsType<BadRequestObjectResult>(await orgs.CreatePatient(org.Id, new OrgPatientRequest("Appa", null, "+1 415 555 0100", null, [])));
        Assert.IsType<OkObjectResult>(await orgs.CreatePatient(org.Id, new OrgPatientRequest("Appa", null, "9876543210", null, [])));
        Assert.IsType<OkObjectResult>(await orgs.CreatePatient(org.Id, new OrgPatientRequest("Amma", null, null, "amma@example.com", [], CreateLogin: false)));
    }

    [Fact]
    public async Task RolesDecideWhatStaffCanDoWithAPatient()
    {
        var db = NewDb();
        var owner = User(db, "owner@example.com");
        var doctor = User(db, "doc@example.com");
        var carer = User(db, "carer@example.com");
        var outsider = User(db, "other@example.com");
        var org = await NewOrg(db, owner);
        var orgs = Orgs(db, owner);
        await orgs.AddMember(org.Id, new AddMemberRequest("Doc", "doc@example.com", null, OrgRoles.Doctor));
        await orgs.AddMember(org.Id, new AddMemberRequest("Carer", "carer@example.com", null, OrgRoles.Caregiver));
        var created = await orgs.CreatePatient(org.Id, new OrgPatientRequest("Appa", null, "9876543210", null, []));
        var patient = db.Patients.Single(p => p.OrganizationId == org.Id);
        var access = new PatientAccessService(db);

        // Not assigned yet: doctor and caregiver can't see the patient; the owner can.
        Assert.False(await access.CanAccessPatientAsync(doctor.Id, patient.Id));
        Assert.True(await access.CanAccessPatientAsync(owner.Id, patient.Id));
        await orgs.Assign(org.Id, patient.Id, new AssignRequest(doctor.Id, OrgRoles.Doctor));
        await orgs.Assign(org.Id, patient.Id, new AssignRequest(carer.Id, OrgRoles.Caregiver));

        Assert.True(await access.CanAsync(doctor.Id, patient.Id, PatientPermission.EditPrescriptions));
        Assert.False(await access.CanAsync(doctor.Id, patient.Id, PatientPermission.EditPatient));
        Assert.True(await access.CanAsync(carer.Id, patient.Id, PatientPermission.RecordDoses));
        Assert.False(await access.CanAsync(carer.Id, patient.Id, PatientPermission.EditPrescriptions));
        Assert.False(await access.CanAccessPatientAsync(outsider.Id, patient.Id));
        // The patient's own login sees it read-only.
        var login = patient.LinkedUserId!.Value;
        Assert.True(await access.CanAsync(login, patient.Id, PatientPermission.View));
        Assert.False(await access.CanAsync(login, patient.Id, PatientPermission.EditPrescriptions));
        // Organisation patients never appear in the creator's individual list.
        Assert.DoesNotContain(patient.Id, await access.GetAccessiblePatientIdsAsync(owner.Id));

        // Removing the caregiver from the organisation ends their access at once.
        var member = db.OrgMembers.Single(m => m.UserId == carer.Id);
        await orgs.RemoveMember(org.Id, member.Id);
        Assert.False(await access.CanAccessPatientAsync(carer.Id, patient.Id));
        Assert.Contains(db.AuditLogs.ToList(), a => a.Action == "member_removed");
        Assert.Contains(db.AuditLogs.ToList(), a => a.Action == "assigned" && a.PatientId == patient.Id);
    }

    [Fact]
    public async Task TheLastOwnerCantBeRemovedOrDemoted()
    {
        var db = NewDb();
        var owner = User(db, "owner@example.com");
        var org = await NewOrg(db, owner);
        var me = db.OrgMembers.Single();
        Assert.IsType<BadRequestObjectResult>(await Orgs(db, owner).RemoveMember(org.Id, me.Id));
        Assert.IsType<BadRequestObjectResult>(await Orgs(db, owner).UpdateMember(org.Id, me.Id, new UpdateMemberRequest(OrgRoles.Manager)));
    }

    [Fact]
    public async Task ManagersCantMakeOwners()
    {
        var db = NewDb();
        var owner = User(db, "owner@example.com");
        var manager = User(db, "manager@example.com");
        var org = await NewOrg(db, owner);
        await Orgs(db, owner).AddMember(org.Id, new AddMemberRequest("M", "manager@example.com", null, OrgRoles.Manager));
        var r = await Orgs(db, manager).AddMember(org.Id, new AddMemberRequest("X", "x@example.com", null, OrgRoles.Owner));
        Assert.Equal(403, Assert.IsType<ObjectResult>(r).StatusCode);
        Assert.IsType<OkObjectResult>(await Orgs(db, manager).AddMember(org.Id, new AddMemberRequest("Carer", "carer2@example.com", null, OrgRoles.Caregiver)));
    }

    [Fact]
    public async Task FiveWrongPasswordsLockTheAccount()
    {
        var db = NewDb();
        User(db, "owner@example.com");
        var auth = Auth(db);
        for (var i = 0; i < AuthService.MaxFailedLogins; i++)
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => auth.Login(new LoginRequest("owner@example.com", "wrong")));
        var locked = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => auth.Login(new LoginRequest("owner@example.com", "password123")));
        Assert.Contains("15 minutes", locked.Message);
    }

    [Fact]
    public async Task SupportEmailUsesTheAccountEmailAsReplyTo()
    {
        var db = NewDb();
        var u = User(db, "family@example.com");
        var mail = new NoEmail();
        var support = new SupportController(db, new GeminiHelpAssistant(new HttpClient(), new ConfigurationBuilder().Build(), Microsoft.Extensions.Logging.Abstractions.NullLogger<GeminiHelpAssistant>.Instance),
            mail, Config, Microsoft.Extensions.Logging.Abstractions.NullLogger<SupportController>.Instance) { ControllerContext = As(u) };
        Assert.IsType<OkObjectResult>(await support.EmailSupport(new SupportEmailRequest("Reminders", "My reminders stopped arriving yesterday.", Page: "/today"), default));
        Assert.Equal("support@tended.test", mail.Sent[0].To);
        Assert.Equal("family@example.com", mail.Sent[0].ReplyTo);
        Assert.Equal("family@example.com", mail.Sent[1].To); // confirmation copy
        Assert.Equal("emailed", db.SupportTickets.Single().Status);
    }

    [Fact]
    public async Task HelpAnswersFromTheGuideWithoutAI()
    {
        var help = new GeminiHelpAssistant(new HttpClient(), new ConfigurationBuilder().Build(), Microsoft.Extensions.Logging.Abstractions.NullLogger<GeminiHelpAssistant>.Instance);
        var a = await help.AskAsync(new HelpAskRequest("How do I use my setup code the first time?"));
        Assert.Contains("setup code", a.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.False(a.SuggestSupport);
        var none = await help.AskAsync(new HelpAskRequest("zzzz qqqq"));
        Assert.True(none.SuggestSupport);
    }

    [Fact]
    public void SetupCodesAreHashedAndCaseInsensitive()
    {
        var code = SetupCodes.NewCode();
        var hash = SetupCodes.Hash(code);
        Assert.True(SetupCodes.Verify(hash, code.ToLowerInvariant().Replace("-", " ")));
        Assert.False(SetupCodes.Verify(hash, "AAAA-AAAA"));
        Assert.True(PhoneNumber.IsIndianMobile(PhoneNumber.TryNormalizeIndian("09845012345")!));
        Assert.False(PhoneNumber.IsIndianMobile(PhoneNumber.TryNormalizeIndian("+14155550100") ?? ""));
    }
}
