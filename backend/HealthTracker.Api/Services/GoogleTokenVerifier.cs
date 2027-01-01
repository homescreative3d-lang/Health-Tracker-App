using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace HealthTracker.Api.Services;

/// <summary>Who Google says is signing in.</summary>
/// <param name="Subject">Permanent id of the Google account. The email can change; this doesn't.</param>
/// <param name="Email">Lower-case email.</param>
/// <param name="Name">Display name, possibly empty.</param>
/// <param name="OwnsEmail">
/// Google runs this mailbox (Gmail or Google Workspace). For other addresses Google checked the email once,
/// when the Google account was made, so someone else may own it now.
/// </param>
public sealed record GoogleIdentity(string Subject, string Email, string Name, bool OwnsEmail);

/// <summary>Checks Google ID tokens.</summary>
public interface IGoogleTokenVerifier
{
    /// <summary>Web client ID shown to the apps; null when Google sign-in isn't set up.</summary>
    string? ClientId { get; }

    /// <summary>Returns the identity in a genuine, current token made for this app.</summary>
    /// <exception cref="SignInException">Not set up, not genuine, or Google can't be reached.</exception>
    Task<GoogleIdentity> VerifyAsync(string credential, CancellationToken ct = default);
}

/// <summary>Verifies the token's signature with Google's public keys, and its issuer, audience and expiry (<c>Google:ClientId</c>).</summary>
public sealed class GoogleTokenVerifier(HttpClient http, IMemoryCache cache, IConfiguration config, ILogger<GoogleTokenVerifier> log) : IGoogleTokenVerifier
{
    const string KeysUrl = "https://www.googleapis.com/oauth2/v3/certs";
    const string KeysEntry = "google.keys";
    const string RefreshedEntry = "google.keys.refreshed";

    /// <inheritdoc />
    public string? ClientId => string.IsNullOrWhiteSpace(config["Google:ClientId"]) ? null : config["Google:ClientId"]!.Trim();

    /// <inheritdoc />
    public async Task<GoogleIdentity> VerifyAsync(string credential, CancellationToken ct = default)
    {
        if (ClientId is not { } audience)
            throw new SignInException(StatusCodes.Status503ServiceUnavailable, "google_unavailable", "Google sign-in isn't set up. Use your email and password.");
        var result = await ValidateAsync(credential, audience, await KeysAsync(false, ct));
        // Google changes its keys every few weeks: look again once, but not for every forged token.
        if (result.Exception is SecurityTokenSignatureKeyNotFoundException && !cache.TryGetValue(RefreshedEntry, out _))
            result = await ValidateAsync(credential, audience, await KeysAsync(true, ct));
        if (!result.IsValid)
        {
            log.LogWarning("Google token refused: {Reason}", result.Exception?.GetType().Name);
            throw Invalid();
        }

        string Claim(string name) => result.Claims.TryGetValue(name, out var v) ? v?.ToString() ?? "" : "";
        var (subject, email) = (Claim("sub"), Claim("email").Trim().ToLowerInvariant());
        if (subject.Length == 0 || email.Length == 0 || !Claim("email_verified").Equals("true", StringComparison.OrdinalIgnoreCase))
            throw Invalid();
        return new GoogleIdentity(subject, email, Claim("name").Trim(), email.EndsWith("@gmail.com") || Claim("hd").Length > 0);
    }

    private static Task<TokenValidationResult> ValidateAsync(string credential, string audience, IEnumerable<SecurityKey> keys) =>
        new JsonWebTokenHandler().ValidateTokenAsync(credential, new TokenValidationParameters
        {
            ValidIssuers = ["https://accounts.google.com", "accounts.google.com"],
            ValidAudience = audience,
            IssuerSigningKeys = keys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ClockSkew = TimeSpan.FromMinutes(1)
        });

    private async Task<IEnumerable<SecurityKey>> KeysAsync(bool refresh, CancellationToken ct)
    {
        if (!refresh && cache.TryGetValue(KeysEntry, out IList<SecurityKey>? known))
            return known!;
        try
        {
            var keys = new JsonWebKeySet(await http.GetStringAsync(KeysUrl, ct)).GetSigningKeys();
            cache.Set(KeysEntry, keys, TimeSpan.FromHours(6));
            if (refresh)
                cache.Set(RefreshedEntry, true, TimeSpan.FromMinutes(1));
            return keys;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogError(ex, "Google's signing keys could not be loaded");
            throw new SignInException(StatusCodes.Status503ServiceUnavailable, "google_unavailable", "We can't reach Google right now. Try again, or use your email and password.");
        }
    }

    private static SignInException Invalid() => new(StatusCodes.Status401Unauthorized, "google_invalid", "Google couldn't confirm this sign-in. Please try again.");
}
