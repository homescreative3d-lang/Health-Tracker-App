using System.Security.Cryptography;
using System.Text;

namespace HealthTracker.Api.Services;

/// <summary>
/// One-time setup codes for accounts an organisation creates: staff give the code to the person,
/// who signs in with their email or mobile number and the code, then sets a password. Codes are
/// random, shown once, and stored only as a salted PBKDF2 hash.
/// </summary>
public static class SetupCodes
{
    /// <summary>How long a code stays valid.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    // No 0/O, 1/I/L: codes are read out over the phone.
    const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    const string PlaceholderDomain = "@mobile.tended.invalid";

    /// <summary>A new code like <c>K7QM-4TZP</c>.</summary>
    public static string NewCode()
    {
        var chars = new char[8];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return $"{new string(chars, 0, 4)}-{new string(chars, 4, 4)}";
    }

    /// <summary>Salted PBKDF2-SHA256 hash of a code, as <c>salt.hash</c> (base64).</summary>
    public static string Hash(string code)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(Normalize(code)), salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    /// <summary>Checks a typed code against a stored hash (case, spaces and dashes ignored).</summary>
    public static bool Verify(string stored, string code)
    {
        var parts = stored.Split('.');
        if (parts.Length != 2)
            return false;
        try
        {
            var salt = Convert.FromBase64String(parts[0]);
            var expected = Convert.FromBase64String(parts[1]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(Normalize(code)), salt, 100_000, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Internal email for an account made with only a mobile number (unique, never shown or mailed).</summary>
    public static string PlaceholderEmail(string phone) => $"m{phone.TrimStart('+')}{PlaceholderDomain}";

    /// <summary>Whether an email is such a placeholder.</summary>
    public static bool IsPlaceholderEmail(string email) => email.EndsWith(PlaceholderDomain, StringComparison.OrdinalIgnoreCase);

    static string Normalize(string code) => new string((code ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}

/// <summary>Thrown when an organisation-created account signs in with a password before setting one.</summary>
public sealed class SetupRequiredException() : Exception("Your account was set up by your care provider. Sign in the first time with the setup code they gave you.");
