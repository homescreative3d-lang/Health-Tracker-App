using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using HealthTracker.Api.Contracts;
using HealthTracker.Api.Data;
using HealthTracker.Api.Domain;
using HealthTracker.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace HealthTracker.Api.Services;
/// <summary>
/// Issues signed JWT access tokens.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Creates an 8-hour JWT carrying the user's id, email and name.
    /// </summary>
    /// <param name="user">The authenticated user.</param>
    string Create(AppUser user);
}

/// <summary>
/// HMAC-SHA256 JWT issuer configured by <c>Jwt:Key</c>, <c>Jwt:Issuer</c> and <c>Jwt:Audience</c>.
/// </summary>
/// <param name="c">Application configuration.</param>
public class TokenService(IConfiguration c, IHttpContextAccessor? http = null) : ITokenService
{
    /// <inheritdoc />
    public string Create(AppUser u)
    {
        var key = c["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key is missing");
        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, u.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new Claim(ClaimTypes.Email, u.Email),
            new Claim(ClaimTypes.Name, u.DisplayName),
            new Claim(JwtRegisteredClaimNames.Iat, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };
        // The phone app refreshes medicine alarms while it is closed. With an 8-hour session it stopped
        // hearing about changed medicines overnight, so its session lasts, and is renewed while in use.
        var expires = string.Equals(http?.HttpContext?.Request.Headers["X-Tended-App"].ToString(), "android", StringComparison.Ordinal) ? DateTime.UtcNow.AddDays(60) : DateTime.UtcNow.AddHours(8);
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(c["Jwt:Issuer"] ?? "HealthTracker", c["Jwt:Audience"] ?? "HealthTrackerWeb", claims, expires: expires, signingCredentials: creds));
    }
}

/// <summary>
/// Account registration and credential verification.
/// </summary>
public interface IAuthService
{
    /// <summary>Starts a new account: checks the details and emails a code. The account is made by <see cref="ConfirmEmail"/>.</summary>
    /// <param name="r">Registration details.</param>
    /// <exception cref="SignInException">Email taken, input invalid, or the code couldn't be sent.</exception>
    Task<EmailCodeSentResponse> Register(RegisterRequest r);

    /// <summary>Checks an emailed code, finishes what it was for (new account, confirmed email, connected Google) and signs in.</summary>
    /// <exception cref="SignInException">Wrong or expired code.</exception>
    Task<AuthResponse> ConfirmEmail(ConfirmEmailRequest r);

    /// <summary>
    /// Verifies credentials and returns a session, or asks for an emailed code when this email gives
    /// access to a patient's record and was never confirmed.
    /// </summary>
    /// <param name="r">Credentials.</param>
    /// <exception cref="UnauthorizedAccessException">Email or password is wrong.</exception>
    Task<SignInOutcome> Login(LoginRequest r);

    /// <summary>Signs in with Google, connecting or creating the account when it's safe to.</summary>
    /// <exception cref="SignInException">Token refused, no account, or the account's password is needed first.</exception>
    Task<SignInOutcome> Google(GoogleSignInRequest r);

    /// <summary>First sign-in of an organisation-created account: checks the setup code and sets the password.</summary>
    Task<AuthResponse> FirstLogin(FirstLoginRequest r);

    /// <summary>
    /// Builds the public user shape, including patient-portal status (linked patient ids and
    /// whether the user may mark their own doses).
    /// </summary>
    Task<UserResponse> ToResponse(AppUser u);
}

/// <summary>A finished sign-in, or the code that has to be entered first.</summary>
public sealed record SignInOutcome(AuthResponse? Session, EmailCodeSentResponse? CodeSent);

/// <summary>
/// EF Core implementation of <see cref="IAuthService"/> using ASP.NET Core Identity password hashing.
/// </summary>
public class AuthService(AppDbContext db, IPasswordHasher<AppUser> h, ITokenService t, INeonObjectStorage storage, IPatientLinker linker, IEmailCodes codes, IGoogleTokenVerifier google) : IAuthService
{
    /// <inheritdoc />
    public async Task<EmailCodeSentResponse> Register(RegisterRequest r)
    {
        // Installed apps from before email codes expect a session here and have nowhere to type a code.
        if (!r.ConfirmEmail)
            throw Refuse("Update the Tended app to create an account.");
        var email = r.Email.Trim().ToLowerInvariant();
        if (!System.Net.Mail.MailAddress.TryCreate(email, out var parsed) || parsed.Address != email || !parsed.Host.Contains('.'))
            throw Refuse("Enter a full email address, for example name@example.com.");
        if (r.Password.Length < 8)
            throw Refuse("Password must be at least 8 characters.");
        if (r.DisplayName.Trim().Length < 2)
            throw Refuse("Name is required.");
        string phone;
        try
        {
            phone = PhoneNumber.Normalize(r.Phone);
        }
        catch (ArgumentException e)
        {
            throw Refuse(e.Message);
        }

        RequireFree(await db.Users.SingleOrDefaultAsync(x => x.Email == email));
        return await codes.SendAsync(new EmailCode
        {
            Email = email,
            DisplayName = r.DisplayName.Trim(),
            Phone = phone,
            TimeZoneId = r.TimeZoneId,
            PasswordHash = h.HashPassword(new AppUser(), r.Password)
        });
    }

    /// <inheritdoc />
    public async Task<AuthResponse> ConfirmEmail(ConfirmEmailRequest r)
    {
        var code = await codes.RedeemAsync(r.ConfirmationId, r.Code);
        if (code.UserId is not Guid id)
            return await CreateAsync(code);
        var u = await db.Users.FindAsync(id);
        if (u is null || u.IsDeleted || u.Email != code.Email)
            throw new UnauthorizedAccessException("This account isn't available any more.");
        u.EmailConfirmedAt = DateTimeOffset.UtcNow;
        u.GoogleSubject = code.GoogleSubject ?? u.GoogleSubject;
        return await SignInAsync(u);
    }

    /// <summary>Refuses an email that already has an account. A closed account is free: its owner can open it again.</summary>
    static void RequireFree(AppUser? existing)
    {
        if (existing is null or { IsDeleted: true })
            return;
        throw Refuse(existing.MustSetPassword
            ? "Your care provider already made an account for this email. Sign in with the setup code they gave you."
            : "An account with this email already exists.");
    }

    static SignInException Refuse(string message) => new(StatusCodes.Status409Conflict, "conflict", message);

    /// <summary>Makes the account, or reopens a closed one, once its email is proven.</summary>
    async Task<AuthResponse> CreateAsync(EmailCode details)
    {
        var u = await db.Users.SingleOrDefaultAsync(x => x.Email == details.Email);
        RequireFree(u);
        if (u is null)
        {
            db.Users.Add(u = new AppUser { Email = details.Email });
            // Start in the device's time zone when the app sends a valid one.
            if (!string.IsNullOrWhiteSpace(details.TimeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(details.TimeZoneId.Trim(), out _))
                u.TimeZoneId = details.TimeZoneId.Trim();
        }

        u.IsDeleted = false;
        u.DeletedAt = null;
        u.DisplayName = details.DisplayName;
        u.Phone = details.Phone;
        u.PasswordHash = details.PasswordHash;
        u.GoogleSubject = details.GoogleSubject;
        u.EmailConfirmedAt = DateTimeOffset.UtcNow;
        if (!await db.Patients.AnyAsync(p => p.UserId == u.Id))
            db.Patients.Add(new Patient { UserId = u.Id });
        return await SignInAsync(u) with { IsNewUser = true };
    }

    /// <summary>Records the sign-in, links patients waiting for this email, and returns a session.</summary>
    async Task<AuthResponse> SignInAsync(AppUser u)
    {
        u.FailedLoginCount = 0;
        u.LockedUntil = null;
        u.LastLoginAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        await linker.LinkByEmailAsync(u);
        return new(await ToResponse(u), t.Create(u));
    }

    /// <inheritdoc />
    public async Task<SignInOutcome> Google(GoogleSignInRequest r)
    {
        var g = await google.VerifyAsync(r.Credential);
        var u = await db.Users.SingleOrDefaultAsync(x => x.GoogleSubject == g.Subject && !x.IsDeleted);
        if (u is not null)
            return new(await SignInAsync(u), null);

        u = await db.Users.SingleOrDefaultAsync(x => x.Email == g.Email);
        var details = new EmailCode { Email = g.Email, GoogleSubject = g.Subject, TimeZoneId = r.TimeZoneId };
        if (u is null or { IsDeleted: true })
        {
            if (!r.CreateAccount)
                throw new SignInException(StatusCodes.Status404NotFound, "google_no_account", $"No Tended account uses {g.Email}.");
            details.DisplayName = g.Name.Length >= 2 ? g.Name : g.Email.Split('@')[0];
            // Nobody knows this password. "Forgot password" sets a real one.
            details.PasswordHash = h.HashPassword(new AppUser(), Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
            return g.OwnsEmail ? new(await CreateAsync(details), null) : new(null, await codes.SendAsync(details));
        }

        if (u.MustSetPassword)
            throw new SetupRequiredException();
        if (u.GoogleSubject is not null)
            throw new SignInException(StatusCodes.Status409Conflict, "google_other_account", "This email is connected to a different Google account. Sign in with your password.");
        // Someone else may have typed this email when the account was made, before emails were confirmed.
        // The password shows that the same person made the account.
        if (u.EmailConfirmedAt is null)
        {
            if (string.IsNullOrEmpty(r.Password))
                throw new SignInException(StatusCodes.Status409Conflict, "google_password_needed", $"You already have a Tended account for {g.Email}. Enter its password once to connect Google.");
            await CheckPasswordAsync(u, r.Password);
        }

        if (!g.OwnsEmail)
        {
            details.UserId = u.Id;
            return new(null, await codes.SendAsync(details));
        }

        u.GoogleSubject = g.Subject;
        u.EmailConfirmedAt ??= DateTimeOffset.UtcNow;
        return new(await SignInAsync(u), null);
    }

    /// <summary>Failed sign-ins in a row before the account is locked for <see cref="LockFor"/>.</summary>
    public const int MaxFailedLogins = 5;
    /// <summary>How long a locked account stays locked.</summary>
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);

    /// <inheritdoc />
    public async Task<SignInOutcome> Login(LoginRequest r)
    {
        var u = await FindByIdentifierAsync(r.Email);
        if (u is null || u.IsDeleted)
            throw new UnauthorizedAccessException("Invalid email, mobile number or password.");
        await CheckPasswordAsync(u, r.Password);
        // This email opens a patient's record, and nobody has checked that it belongs to this person.
        if (r.ConfirmEmail && u.EmailConfirmedAt is null && codes.CanSend
            && await db.Patients.AnyAsync(p => p.Email == u.Email && p.UserId != u.Id && !p.IsArchived))
            return new(null, await codes.SendAsync(new EmailCode { Email = u.Email, UserId = u.Id }));
        return new(await SignInAsync(u), null);
    }

    /// <summary>Checks a password, counting wrong ones and locking the account after <see cref="MaxFailedLogins"/>.</summary>
    async Task CheckPasswordAsync(AppUser u, string password)
    {
        if (u.LockedUntil > DateTimeOffset.UtcNow)
            throw new UnauthorizedAccessException("Too many wrong passwords. Try again in 15 minutes, or reset your password.");
        if (u.MustSetPassword)
            throw new SetupRequiredException();
        var result = h.VerifyHashedPassword(u, u.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed)
        {
            u.FailedLoginCount++;
            if (u.FailedLoginCount >= MaxFailedLogins)
            {
                u.LockedUntil = DateTimeOffset.UtcNow.Add(LockFor);
                u.FailedLoginCount = 0;
            }
            await db.SaveChangesAsync();
            throw new UnauthorizedAccessException("Invalid email, mobile number or password.");
        }
        // Hashes made with older, weaker settings are upgraded on a successful sign-in.
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            u.PasswordHash = h.HashPassword(u, password);
    }

    public async Task<AuthResponse> FirstLogin(FirstLoginRequest r)
    {
        var u = await FindByIdentifierAsync(r.Identifier);
        if (u is null || u.IsDeleted || !u.MustSetPassword || string.IsNullOrEmpty(u.SetupCodeHash))
            throw new UnauthorizedAccessException("That setup code isn't valid. Ask your care provider for a new one.");
        if (u.LockedUntil > DateTimeOffset.UtcNow)
            throw new UnauthorizedAccessException("Too many wrong codes. Try again in 15 minutes.");
        if (u.SetupCodeExpiresAt < DateTimeOffset.UtcNow)
            throw new UnauthorizedAccessException("This setup code has expired. Ask your care provider for a new one.");
        if (!SetupCodes.Verify(u.SetupCodeHash, r.SetupCode))
        {
            u.FailedLoginCount++;
            if (u.FailedLoginCount >= MaxFailedLogins)
            {
                u.LockedUntil = DateTimeOffset.UtcNow.Add(LockFor);
                u.FailedLoginCount = 0;
            }
            await db.SaveChangesAsync();
            throw new UnauthorizedAccessException("That setup code isn't valid. Check it and try again.");
        }
        if (r.NewPassword.Length < 8)
            throw new InvalidOperationException("Choose a password of at least 8 characters.");
        u.PasswordHash = h.HashPassword(u, r.NewPassword);
        u.MustSetPassword = false;
        u.SetupCodeHash = null;
        u.SetupCodeExpiresAt = null;
        u.FailedLoginCount = 0;
        u.LockedUntil = null;
        u.LastLoginAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return new(await ToResponse(u), t.Create(u));
    }

    /// <summary>
    /// Finds an account by email, or by mobile number (Indian numbers may omit +91). A mobile
    /// number shared by several accounts can't be used to sign in.
    /// </summary>
    async Task<AppUser?> FindByIdentifierAsync(string identifier)
    {
        var value = (identifier ?? "").Trim();
        if (value.Contains('@'))
        {
            var email = value.ToLowerInvariant();
            return await db.Users.SingleOrDefaultAsync(x => x.Email == email);
        }
        var phone = PhoneNumber.TryNormalizeIndian(value);
        if (phone is null)
            return null;
        var matches = await db.Users.Where(x => x.Phone == phone && !x.IsDeleted).Take(2).ToListAsync();
        if (matches.Count > 1)
            throw new UnauthorizedAccessException("More than one account uses this mobile number. Sign in with your email instead.");
        return matches.FirstOrDefault();
    }

    public async Task<UserResponse> ToResponse(AppUser u)
    {
        var linked = await db.Patients.Where(p => p.LinkedUserId == u.Id && !p.IsArchived).Select(p => new { p.Id, p.CanMarkOwnDoses, p.OrganizationId }).ToListAsync();
        var orgs = await db.OrgMembers.Where(m => m.UserId == u.Id && m.Status == "active")
            .Join(db.Organizations.Where(o => !o.IsDeleted), m => m.OrganizationId, o => o.Id, (m, o) => new OrgMembershipResponse(o.Id, o.Name, m.Role))
            .ToListAsync();
        var createdBy = u.CreatedByOrganizationId is Guid cid
            ? await db.Organizations.Where(o => o.Id == cid).Select(o => o.Name).FirstOrDefaultAsync()
            : null;
        return new UserResponse(u.Id, PublicEmail(u.Email), u.DisplayName, u.TimeZoneId,
            string.IsNullOrWhiteSpace(u.ProfileImageUrl) ? null : storage.GetReadUrl("users", u.ProfileImageUrl),
            u.Phone, linked.Count > 0, linked.Select(x => x.Id).ToList(), linked.Any(x => x.CanMarkOwnDoses),
            u.EnterpriseAccess, orgs, u.IndividualProfile || linked.Count == 0, createdBy,
            linked.Where(x => x.OrganizationId != null).Select(x => x.Id).ToList());
    }

    /// <summary>Accounts created with only a mobile number get an internal placeholder email; it's never shown.</summary>
    public static string PublicEmail(string email) => SetupCodes.IsPlaceholderEmail(email) ? "" : email;
}
