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
public class TokenService(IConfiguration c) : ITokenService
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
            new Claim(ClaimTypes.Name, u.DisplayName)
        };
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(c["Jwt:Issuer"] ?? "HealthTracker", c["Jwt:Audience"] ?? "HealthTrackerWeb", claims, expires: DateTime.UtcNow.AddHours(8), signingCredentials: creds));
    }
}

/// <summary>
/// Account registration and credential verification.
/// </summary>
public interface IAuthService
{
    /// <summary>
    /// Creates a user (and an empty patient record for onboarding) and returns a session.
    /// </summary>
    /// <param name="r">Registration details.</param>
    /// <exception cref="InvalidOperationException">Email taken or input invalid.</exception>
    Task<AuthResponse> Register(RegisterRequest r);

    /// <summary>
    /// Verifies credentials and returns a session.
    /// </summary>
    /// <param name="r">Credentials.</param>
    /// <exception cref="UnauthorizedAccessException">Email or password is wrong.</exception>
    Task<AuthResponse> Login(LoginRequest r);

    /// <summary>First sign-in of an organisation-created account: checks the setup code and sets the password.</summary>
    Task<AuthResponse> FirstLogin(FirstLoginRequest r);

    /// <summary>
    /// Builds the public user shape, including patient-portal status (linked patient ids and
    /// whether the user may mark their own doses).
    /// </summary>
    Task<UserResponse> ToResponse(AppUser u);
}

/// <summary>
/// EF Core implementation of <see cref="IAuthService"/> using ASP.NET Core Identity password hashing.
/// </summary>
public class AuthService(AppDbContext db, IPasswordHasher<AppUser> h, ITokenService t, INeonObjectStorage storage, IPatientLinker linker) : IAuthService
{
    /// <inheritdoc />
    public async Task<AuthResponse> Register(RegisterRequest r)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        if (r.Password.Length < 8)
            throw new InvalidOperationException("Password must be at least 8 characters.");
        if (r.DisplayName.Trim().Length < 2)
            throw new InvalidOperationException("Name is required.");
        string phone;
        try
        {
            phone = PhoneNumber.Normalize(r.Phone);
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException(e.Message);
        }

        var existing = await db.Users.SingleOrDefaultAsync(x => x.Email == email);
        AppUser u;
        if (existing is { IsDeleted: true })
        {
            // Soft-deleted account: signing up again with the same email reactivates it.
            u = existing;
            u.IsDeleted = false;
            u.DeletedAt = null;
            u.DisplayName = r.DisplayName.Trim();
            u.Phone = phone;
            u.PasswordHash = h.HashPassword(u, r.Password);
            if (!await db.Patients.AnyAsync(p => p.UserId == u.Id))
                db.Patients.Add(new Patient { UserId = u.Id });
        }
        else if (existing is { MustSetPassword: true })
        {
            throw new InvalidOperationException("Your care provider already made an account for this email. Sign in with the setup code they gave you.");
        }
        else if (existing is not null)
        {
            throw new InvalidOperationException("An account with this email already exists.");
        }
        else
        {
            u = new AppUser { Email = email, DisplayName = r.DisplayName.Trim(), Phone = phone };
            u.PasswordHash = h.HashPassword(u, r.Password);
            // Start in the device's time zone when the browser sends a valid one.
            if (!string.IsNullOrWhiteSpace(r.TimeZoneId))
            {
                try
                {
                    TimeZoneInfo.FindSystemTimeZoneById(r.TimeZoneId.Trim());
                    u.TimeZoneId = r.TimeZoneId.Trim();
                }
                catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
                {
                    // keep the default
                }
            }
            db.Users.Add(u);
            db.Patients.Add(new Patient { UserId = u.Id });
        }

        await db.SaveChangesAsync();
        await linker.LinkByEmailAsync(u);
        return new(await ToResponse(u), t.Create(u));
    }

    /// <inheritdoc />
    /// <summary>Failed sign-ins in a row before the account is locked for <see cref="LockFor"/>.</summary>
    public const int MaxFailedLogins = 5;
    /// <summary>How long a locked account stays locked.</summary>
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);

    public async Task<AuthResponse> Login(LoginRequest r)
    {
        var u = await FindByIdentifierAsync(r.Email);
        if (u is null || u.IsDeleted)
            throw new UnauthorizedAccessException("Invalid email, mobile number or password.");
        if (u.LockedUntil > DateTimeOffset.UtcNow)
            throw new UnauthorizedAccessException("Too many wrong passwords. Try again in 15 minutes, or reset your password.");
        if (u.MustSetPassword)
            throw new SetupRequiredException();
        var result = h.VerifyHashedPassword(u, u.PasswordHash, r.Password);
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
            u.PasswordHash = h.HashPassword(u, r.Password);
        u.FailedLoginCount = 0;
        u.LockedUntil = null;
        u.LastLoginAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        await linker.LinkByEmailAsync(u);
        return new(await ToResponse(u), t.Create(u));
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
