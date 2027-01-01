using System.Net;
using System.Security.Cryptography;
using HealthTracker.Api.Contracts;
using HealthTracker.Api.Controllers;
using HealthTracker.Api.Data;
using HealthTracker.Api.Models;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace HealthTracker.Tests;

/// <summary>Emailed codes and Google sign-in, with real token signatures. Only Google's key server and the mailbox are fakes.</summary>
public sealed class SignInTests
{
    const string ClientId = "tended-test.apps.googleusercontent.com";

    /// <summary>Everything one test needs, wired as in the app.</summary>
    private sealed class World
    {
        public readonly AppDbContext Db = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        public readonly Mailbox Mail = new();
        public readonly GoogleServer Google = new();
        public readonly Dictionary<string, string?> Settings = new() { ["Jwt:Key"] = "test-key-test-key-test-key-test-key-1234", ["Google:ClientId"] = ClientId };
        public readonly EmailCodes Codes;
        public readonly AuthService Auth;
        public readonly AuthController Api;
        readonly IConfigurationRoot config;

        public World()
        {
            config = new ConfigurationBuilder().AddInMemoryCollection(Settings).Build();
            Codes = new EmailCodes(Db, Mail, new Production(), NullLogger<EmailCodes>.Instance);
            var verifier = new GoogleTokenVerifier(new HttpClient(Google), new MemoryCache(new MemoryCacheOptions()), config, NullLogger<GoogleTokenVerifier>.Instance);
            Auth = new AuthService(Db, new PasswordHasher<AppUser>(), new TokenService(config), new NoStorage(), new PatientLinker(Db, new NoPush()), Codes, verifier);
            Api = new AuthController(Auth, Codes, verifier, Db);
        }

        public void Set(string key, string? value) => config[key] = value;

        public async Task<AppUser> Account(string email, bool confirmed = false, string password = "password123")
        {
            var u = new AppUser { Email = email, DisplayName = "Asha", EmailConfirmedAt = confirmed ? DateTimeOffset.UtcNow : null };
            u.PasswordHash = new PasswordHasher<AppUser>().HashPassword(u, password);
            Db.Users.Add(u);
            await Db.SaveChangesAsync();
            return u;
        }

        /// <summary>A patient record, owned by a caregiver, that carries this email.</summary>
        public async Task<Patient> PatientWith(string email)
        {
            var p = new Patient { UserId = (await Account($"carer-{Guid.NewGuid():N}@example.com", true)).Id, Name = "Kamala", Email = email };
            Db.Patients.Add(p);
            await Db.SaveChangesAsync();
            return p;
        }

        public Task<EmailCodeSentResponse> SignUp(string email = "new@example.com") =>
            Auth.Register(new RegisterRequest(email, "password123", "New Person", "+919845012345", "Europe/London", true));
    }

    // ---- Emailed codes ----

    [Fact]
    public async Task SignUpCreatesNothingUntilTheCodeIsEntered()
    {
        var w = new World();
        var patient = await w.PatientWith("new@example.com");
        var sent = await w.SignUp(" New@Example.com ");
        Assert.False(await w.Db.Users.AnyAsync(u => u.Email == "new@example.com"));
        Assert.Null(patient.LinkedUserId);
        Assert.Equal("new@example.com", w.Mail.To);
        Assert.DoesNotContain(w.Mail.Code, (await w.Db.EmailCodes.SingleAsync()).CodeHash);

        var session = await w.Auth.ConfirmEmail(new(sent.ConfirmationId, w.Mail.Code));
        Assert.True(session.IsNewUser);
        var user = await w.Db.Users.SingleAsync(u => u.Email == "new@example.com");
        Assert.NotNull(user.EmailConfirmedAt);
        Assert.Equal(("New Person", "+919845012345", "Europe/London"), (user.DisplayName, user.Phone, user.TimeZoneId));
        Assert.Equal(user.Id, patient.LinkedUserId);
        Assert.Empty(w.Db.EmailCodes);
        Assert.NotNull((await w.Auth.Login(new("new@example.com", "password123"))).Session);
    }

    [Fact]
    public async Task ACodeWorksOnce()
    {
        var w = new World();
        var sent = await w.SignUp();
        await w.Auth.ConfirmEmail(new(sent.ConfirmationId, w.Mail.Code));
        Assert.Equal("code_ended", await Refused(() => w.Auth.ConfirmEmail(new(sent.ConfirmationId, w.Mail.Code))));
    }

    [Fact]
    public async Task FiveWrongCodesEndTheRequestEvenForTheRightCode()
    {
        var w = new World();
        var sent = await w.SignUp();
        for (var i = 1; i <= 5; i++)
            Assert.Equal(i < 5 ? "code_wrong" : "code_ended", await Refused(() => w.Auth.ConfirmEmail(new(sent.ConfirmationId, w.Mail.WrongCode))));
        Assert.Equal("code_ended", await Refused(() => w.Auth.ConfirmEmail(new(sent.ConfirmationId, w.Mail.Code))));
        Assert.Equal("code_ended", await Refused(() => w.Codes.ResendAsync(sent.ConfirmationId)));
        Assert.Empty(w.Db.Users);
    }

    [Fact]
    public async Task ExpiredCodesAreRefusedAndANewOneReplacesTheOld()
    {
        var w = new World();
        var sent = await w.SignUp();
        var first = w.Mail.Code;
        Assert.Equal("too_many_codes", await Refused(() => w.Codes.ResendAsync(sent.ConfirmationId)));
        var row = await w.Db.EmailCodes.SingleAsync();
        row.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        row.SentAt = DateTimeOffset.UtcNow.AddMinutes(-16);
        await w.Db.SaveChangesAsync();
        Assert.Equal("code_expired", await Refused(() => w.Auth.ConfirmEmail(new(sent.ConfirmationId, first))));
        await w.Codes.ResendAsync(sent.ConfirmationId);
        if (first != w.Mail.Code)
            Assert.Equal("code_wrong", await Refused(() => w.Auth.ConfirmEmail(new(sent.ConfirmationId, first))));
        Assert.NotNull(await w.Auth.ConfirmEmail(new(sent.ConfirmationId, w.Mail.Code)));
    }

    [Fact]
    public async Task OneEmailGetsAtMostFiveRequestsAnHour()
    {
        var w = new World();
        for (var i = 0; i < 5; i++)
            await w.SignUp();
        Assert.Equal("too_many_codes", await Refused(() => w.SignUp()));
        Assert.Equal(5, w.Mail.Count);
    }

    [Fact]
    public async Task AnotherPersonsSignUpForTheSameEmailCannotChangeMine()
    {
        var w = new World();
        var mine = await w.SignUp();
        var myCode = w.Mail.Code;
        await w.Auth.Register(new RegisterRequest("new@example.com", "attackers-password", "Attacker", ConfirmEmail: true));
        await w.Auth.ConfirmEmail(new(mine.ConfirmationId, myCode));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.Auth.Login(new("new@example.com", "attackers-password")));
        Assert.Equal("New Person", (await w.Db.Users.SingleAsync()).DisplayName);
    }

    [Fact]
    public async Task AClosedAccountOpensAgainOnlyWithTheCode()
    {
        var w = new World();
        var u = await w.Account("new@example.com", true, "old-password");
        u.IsDeleted = true;
        await w.Db.SaveChangesAsync();
        var sent = await w.SignUp();
        Assert.True(u.IsDeleted);
        Assert.Equal("Asha", u.DisplayName);
        await w.Auth.ConfirmEmail(new(sent.ConfirmationId, w.Mail.Code));
        Assert.False(u.IsDeleted);
        Assert.Single(w.Db.Users);
    }

    [Theory]
    [InlineData("taken@example.com")]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("Name <x@example.com>")]
    public async Task BadOrTakenEmailsGetNoCode(string email)
    {
        var w = new World();
        await w.Account("taken@example.com");
        Assert.Equal("conflict", await Refused(() => w.SignUp(email)));
        Assert.Equal(0, w.Mail.Count);
    }

    [Fact]
    public async Task OlderAppsAreToldToUpdate()
    {
        var w = new World();
        Assert.Equal("conflict", await Refused(() => w.Auth.Register(new("new@example.com", "password123", "New Person"))));
        Assert.NotNull((await w.Auth.Login(new((await w.Account("old@example.com")).Email, "password123"))).Session);
    }

    [Fact]
    public async Task WithoutWorkingEmailSignUpSaysSo()
    {
        var w = new World { Mail = { Works = false } };
        Assert.Equal("email_unavailable", await Refused(() => w.SignUp()));
    }

    [Fact]
    public async Task AnUnconfirmedEmailNeedsACodeBeforeItOpensAPatientsRecord()
    {
        var w = new World();
        var patient = await w.PatientWith("kamala@example.com");
        await w.Account("kamala@example.com");
        // An older app still signs in, but is not linked to the patient.
        Assert.NotNull((await w.Auth.Login(new("kamala@example.com", "password123"))).Session);
        Assert.Null(patient.LinkedUserId);

        var outcome = await w.Auth.Login(new("kamala@example.com", "password123", true));
        Assert.Null(outcome.Session);
        Assert.Null(patient.LinkedUserId);
        var session = await w.Auth.ConfirmEmail(new(outcome.CodeSent!.ConfirmationId, w.Mail.Code));
        Assert.Contains(patient.Id, session.User.LinkedPatientIds!);
        Assert.NotNull((await w.Auth.Login(new("kamala@example.com", "password123", true))).Session); // asked once
    }

    [Fact]
    public async Task AWrongPasswordNeverSendsACode()
    {
        var w = new World();
        await w.PatientWith("kamala@example.com");
        await w.Account("kamala@example.com");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.Auth.Login(new("kamala@example.com", "wrong-password", true)));
        Assert.Equal(0, w.Mail.Count);
    }

    [Fact]
    public async Task ACaregiverAddingAnEmailLinksOnlyConfirmedAccounts()
    {
        var w = new World();
        var user = await w.Account("kamala@example.com");
        var patient = await w.PatientWith("kamala@example.com");
        var linker = new PatientLinker(w.Db, new NoPush());
        await linker.SyncPatientAsync(patient, "");
        Assert.Null(patient.LinkedUserId);
        user.EmailConfirmedAt = DateTimeOffset.UtcNow;
        await w.Db.SaveChangesAsync();
        await linker.SyncPatientAsync(patient, "");
        Assert.Equal(user.Id, patient.LinkedUserId);
    }

    // ---- Google ----

    [Fact]
    public async Task ANewPersonIsAskedBeforeAnAccountIsMade()
    {
        var w = new World();
        var token = w.Google.Token("priya@gmail.com", "g-1", "Priya");
        Assert.Equal("google_no_account", await Refused(() => w.Auth.Google(new(token))));
        Assert.Empty(w.Db.Users);
        var outcome = await w.Auth.Google(new(token, CreateAccount: true, TimeZoneId: "Europe/London"));
        Assert.True(outcome.Session!.IsNewUser);
        var u = await w.Db.Users.SingleAsync();
        Assert.Equal(("priya@gmail.com", "Priya", "g-1", "Europe/London"), (u.Email, u.DisplayName, u.GoogleSubject, u.TimeZoneId));
        Assert.NotNull(u.EmailConfirmedAt);
        Assert.Single(w.Db.Patients);
        Assert.False((await w.Auth.Google(new(token))).Session!.IsNewUser);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.Auth.Login(new("priya@gmail.com", "")));
    }

    [Fact]
    public async Task AConfirmedAccountConnectsAndKeepsWorkingWhenTheGoogleEmailChanges()
    {
        var w = new World();
        var u = await w.Account("priya@gmail.com", confirmed: true);
        Assert.Equal(u.Id, (await w.Auth.Google(new(w.Google.Token("priya@gmail.com", "g-1")))).Session!.User.Id);
        Assert.Equal(u.Id, (await w.Auth.Google(new(w.Google.Token("new.name@gmail.com", "g-1")))).Session!.User.Id);
        Assert.NotNull((await w.Auth.Login(new("priya@gmail.com", "password123"))).Session);
    }

    [Fact]
    public async Task AnUnconfirmedAccountNeedsItsPasswordOnce()
    {
        var w = new World();
        var u = await w.Account("priya@gmail.com");
        var token = w.Google.Token("priya@gmail.com", "g-1");
        Assert.Equal("google_password_needed", await Refused(() => w.Auth.Google(new(token, true))));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.Auth.Google(new(token, true, "wrong-password")));
        Assert.Equal(1, u.FailedLoginCount);
        Assert.Null(u.GoogleSubject);
        Assert.NotNull((await w.Auth.Google(new(token, true, "password123"))).Session);
        Assert.NotNull((await w.Auth.Google(new(token))).Session);
    }

    [Fact]
    public async Task GuessingThePasswordThroughGoogleLocksTheAccountToo()
    {
        var w = new World();
        await w.Account("priya@gmail.com");
        var token = w.Google.Token("priya@gmail.com", "g-1");
        for (var i = 0; i < AuthService.MaxFailedLogins; i++)
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.Auth.Google(new(token, false, "wrong-password")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.Auth.Google(new(token, false, "password123")));
    }

    [Fact]
    public async Task ADifferentGoogleAccountCannotTakeOver()
    {
        var w = new World();
        await w.Account("priya@gmail.com", confirmed: true);
        await w.Auth.Google(new(w.Google.Token("priya@gmail.com", "g-1")));
        Assert.Equal("google_other_account", await Refused(() => w.Auth.Google(new(w.Google.Token("priya@gmail.com", "g-2")))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMailboxGoogleDoesNotRunNeedsACode(bool hasAccount)
    {
        var w = new World();
        if (hasAccount)
            await w.Account("priya@example.com", confirmed: true);
        var outcome = await w.Auth.Google(new(w.Google.Token("priya@example.com", "g-1", "Priya"), CreateAccount: true));
        Assert.Null(outcome.Session);
        Assert.False(await w.Db.Users.AnyAsync(u => u.GoogleSubject != null));
        await w.Auth.ConfirmEmail(new(outcome.CodeSent!.ConfirmationId, w.Mail.Code));
        Assert.Equal("g-1", (await w.Db.Users.SingleAsync()).GoogleSubject);
        Assert.NotNull((await w.Auth.Google(new(w.Google.Token("priya@example.com", "g-1")))).Session);
    }

    [Fact]
    public async Task AWorkspaceMailboxNeedsNoCode()
    {
        var w = new World();
        Assert.NotNull((await w.Auth.Google(new(w.Google.Token("nurse@carehome.in", "g-1", domain: "carehome.in"), CreateAccount: true))).Session);
        Assert.Equal(0, w.Mail.Count);
    }

    [Fact]
    public async Task AnAccountWaitingForItsSetupCodeCannotSkipIt()
    {
        var w = new World();
        var u = await w.Account("nurse@gmail.com");
        u.MustSetPassword = true;
        await w.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<SetupRequiredException>(() => w.Auth.Google(new(w.Google.Token("nurse@gmail.com", "g-1"), true)));
    }

    public static IEnumerable<object[]> Forged() =>
    [
        ["for another app", (Func<GoogleServer, string>)(g => g.Token("priya@gmail.com", "g-1", audience: "other-app"))],
        ["from someone else", (Func<GoogleServer, string>)(g => g.Token("priya@gmail.com", "g-1", issuer: "https://evil.example"))],
        ["expired", (Func<GoogleServer, string>)(g => g.Token("priya@gmail.com", "g-1", expires: DateTime.UtcNow.AddMinutes(-5)))],
        ["unconfirmed email", (Func<GoogleServer, string>)(g => g.Token("priya@gmail.com", "g-1", verified: false))],
        ["signed with another key", (Func<GoogleServer, string>)(_ => new GoogleServer().Token("priya@gmail.com", "g-1"))],
        ["changed after signing", (Func<GoogleServer, string>)(g => Tamper(g.Token("victim@gmail.com", "g-9"), g.Token("priya@gmail.com", "g-1")))],
        ["signed with the public key as a secret", (Func<GoogleServer, string>)(g => g.HmacToken("priya@gmail.com"))],
        ["unsigned", (Func<GoogleServer, string>)(g => new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(g.Descriptor("priya@gmail.com", "g-1")))],
        ["rubbish", (Func<GoogleServer, string>)(_ => "not.a.token")],
        ["empty", (Func<GoogleServer, string>)(_ => "")]
    ];

    [Theory]
    [MemberData(nameof(Forged))]
    public async Task ForgedTokensAreRefused(string what, object make)
    {
        var w = new World();
        await w.Account("priya@gmail.com", confirmed: true);
        Assert.Equal((what, "google_invalid"), (what, await Refused(() => w.Auth.Google(new(((Func<GoogleServer, string>)make)(w.Google), true)))));
        Assert.Null((await w.Db.Users.SingleAsync()).GoogleSubject);
    }

    [Fact]
    public async Task NewGoogleKeysAreFetchedOnceAndForgeriesDoNotCauseAFlood()
    {
        var w = new World();
        await w.Auth.Google(new(w.Google.Token("priya@gmail.com", "g-1"), true));
        await w.Auth.Google(new(w.Google.Token("priya@gmail.com", "g-1")));
        Assert.Equal(1, w.Google.Requests);
        w.Google.ChangeKey();
        Assert.NotNull((await w.Auth.Google(new(w.Google.Token("priya@gmail.com", "g-1")))).Session);
        Assert.Equal(2, w.Google.Requests);
        for (var i = 0; i < 5; i++)
            await Refused(() => w.Auth.Google(new(new GoogleServer().Token("priya@gmail.com", "g-1"))));
        Assert.Equal(2, w.Google.Requests);
    }

    [Fact]
    public async Task WhenGoogleIsDownOrNotSetUpItSaysSo()
    {
        var w = new World { Google = { Down = true } };
        Assert.Equal("google_unavailable", await Refused(() => w.Auth.Google(new(w.Google.Token("priya@gmail.com", "g-1")))));
        w.Set("Google:ClientId", " ");
        Assert.Equal("google_unavailable", await Refused(() => w.Auth.Google(new("x"))));
        Assert.Null(((SignInOptionsResponse)((OkObjectResult)w.Api.Options().Result!).Value!).GoogleClientId);
    }

    [Fact]
    public async Task ResponsesUseTheDocumentedStatusAndCode()
    {
        var w = new World();
        var sent = Assert.IsType<AcceptedResult>(await w.Api.Register(new("new@example.com", "password123", "New Person", ConfirmEmail: true)));
        var id = Assert.IsType<EmailCodeSentResponse>(sent.Value).ConfirmationId;
        Assert.Equal((400, "code_wrong"), Problem(await w.Api.ConfirmEmail(new(id, w.Mail.WrongCode))));
        Assert.Equal((429, "too_many_codes"), Problem(await w.Api.ResendCode(new(id))));
        Assert.IsType<AuthResponse>(Assert.IsType<OkObjectResult>(await w.Api.ConfirmEmail(new(id, w.Mail.Code))).Value);
        Assert.Equal((401, "invalid_login"), Problem(await w.Api.Login(new("new@example.com", "wrong-password"))));
        Assert.Equal((404, "google_no_account"), Problem(await w.Api.Google(new(w.Google.Token("priya@gmail.com", "g-1")))));
    }

    // ---- Helpers ----

    static (int?, string?) Problem(IActionResult r)
    {
        var o = Assert.IsAssignableFrom<ObjectResult>(r);
        return (o.StatusCode, o.Value!.GetType().GetProperty("code")!.GetValue(o.Value) as string);
    }

    static async Task<string> Refused(Func<Task> act) => (await Assert.ThrowsAsync<SignInException>(act)).Code;

    /// <summary>The payload of one token with the signature of another.</summary>
    static string Tamper(string payload, string signature) => string.Join('.', payload.Split('.')[0], payload.Split('.')[1], signature.Split('.')[2]);

    private sealed class Mailbox : IEmailSender
    {
        string body = "";
        public bool Works { get; set; } = true;
        public int Count { get; private set; }
        public string To { get; private set; } = "";
        public string Code => System.Text.RegularExpressions.Regex.Match(body, @"\b\d{6}\b").Value;
        public string WrongCode => Code == "000000" ? "111111" : "000000";
        public bool IsConfigured => true;
        public Task<bool> SendAsync(string to, string subject, string text, string? replyTo = null, CancellationToken ct = default)
        {
            if (!Works)
                return Task.FromResult(false);
            (To, body) = (to, text);
            Count++;
            return Task.FromResult(true);
        }
    }

    /// <summary>Signs tokens and serves the matching public key, like Google.</summary>
    public sealed class GoogleServer : HttpMessageHandler
    {
        RsaSecurityKey key = NewKey();
        public bool Down { get; set; }
        public int Requests { get; private set; }
        static RsaSecurityKey NewKey() => new(RSA.Create(2048)) { KeyId = Guid.NewGuid().ToString("N") };
        public void ChangeKey() => key = NewKey();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            if (Down)
                throw new HttpRequestException("unreachable");
            var p = key.Rsa.ExportParameters(false);
            var json = $$"""{"keys":[{"kty":"RSA","use":"sig","alg":"RS256","kid":"{{key.KeyId}}","n":"{{Base64UrlEncoder.Encode(p.Modulus)}}","e":"{{Base64UrlEncoder.Encode(p.Exponent)}}"}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }

        public SecurityTokenDescriptor Descriptor(string email, string subject, string name = "", string audience = ClientId, string issuer = "https://accounts.google.com", DateTime? expires = null, bool verified = true, string? domain = null)
        {
            var claims = new Dictionary<string, object> { ["sub"] = subject, ["email"] = email, ["email_verified"] = verified, ["name"] = name };
            if (domain is not null)
                claims["hd"] = domain;
            var end = expires ?? DateTime.UtcNow.AddHours(1);
            return new SecurityTokenDescriptor { Issuer = issuer, Audience = audience, Claims = claims, Expires = end, NotBefore = end.AddHours(-1), IssuedAt = end.AddHours(-1) };
        }

        public string Token(string email, string subject, string name = "", string audience = ClientId, string issuer = "https://accounts.google.com", DateTime? expires = null, bool verified = true, string? domain = null)
        {
            var d = Descriptor(email, subject, name, audience, issuer, expires, verified, domain);
            d.SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256);
            return new JsonWebTokenHandler().CreateToken(d);
        }

        public string HmacToken(string email)
        {
            var d = Descriptor(email, "g-1");
            d.SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key.Rsa.ExportSubjectPublicKeyInfo()) { KeyId = key.KeyId }, SecurityAlgorithms.HmacSha256);
            return new JsonWebTokenHandler().CreateToken(d);
        }
    }

    private sealed class NoPush : IPushNotificationService
    {
        public Task<bool> SendToUsersAsync(IEnumerable<Guid> userIds, string title, string body, string type, Guid? doseId = null, CancellationToken ct = default, string? medicineForm = null) => Task.FromResult(false);
        public Task<PushTestResult> SendTestAsync(Guid userId, CancellationToken ct = default) => Task.FromResult(new PushTestResult(true, 0, 0, 0, null, null));
    }

    private sealed class NoStorage : INeonObjectStorage
    {
        public bool IsConfigured => true;
        public Task<string> PutDataUrlAsync(string bucket, string key, string dataUrl, CancellationToken ct = default) => Task.FromResult(key);
        public Task<(string Key, string MimeType, long Size)> PutFileDataUrlAsync(string bucket, string key, string mimeType, string dataUrl, CancellationToken ct = default) => Task.FromResult((key, mimeType, 1L));
        public Task DeleteAsync(string bucket, string key, CancellationToken ct = default) => Task.CompletedTask;
        public string GetReadUrl(string bucket, string key) => key;
        public Task<(Stream Content, string ContentType, long Length)?> OpenReadAsync(string bucket, string key, CancellationToken ct = default) => Task.FromResult<(Stream, string, long)?>(null);
    }

    private sealed class Production : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "";
        public string ContentRootPath { get; set; } = "";
        public string WebRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
