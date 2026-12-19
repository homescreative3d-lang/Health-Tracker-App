using System.Text.RegularExpressions;

namespace HealthTracker.Api.Domain;

/// <summary>
/// Phone numbers are stored in E.164 form (<c>+</c> country code + number, digits only),
/// which every dialer understands through <c>tel:</c> links.
/// </summary>
public static partial class PhoneNumber
{
    [GeneratedRegex(@"^\+[1-9]\d{6,14}$")]
    private static partial Regex E164();

    /// <summary>
    /// Normalizes user input like "+91 98450-12345" to "+919845012345".
    /// </summary>
    /// <param name="input">Raw input (may be empty).</param>
    /// <returns>The normalized number, or "" for empty input.</returns>
    /// <exception cref="ArgumentException">Not a valid international number with country code.</exception>
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return "";
        var digits = new string(input.Where(c => char.IsDigit(c) || c == '+').ToArray());
        if (digits.StartsWith("00"))
            digits = "+" + digits[2..];
        if (!E164().IsMatch(digits))
            throw new ArgumentException("Enter the phone number with its country code, e.g. +91 98450 12345.");
        return digits;
    }

    [GeneratedRegex(@"^\+91[6-9]\d{9}$")]
    private static partial Regex IndianMobile();

    /// <summary>Whether a normalized number is an Indian mobile number (+91 followed by 10 digits starting 6–9).</summary>
    /// <param name="normalized">Number in E.164 format.</param>
    public static bool IsIndianMobile(string normalized) => IndianMobile().IsMatch(normalized);

    /// <summary>
    /// Normalizes a sign-in or contact number, accepting a 10-digit Indian mobile without +91
    /// (and a leading 0). Returns null when it isn't a valid number.
    /// </summary>
    /// <param name="input">Raw input.</param>
    public static string? TryNormalizeIndian(string? input)
    {
        var digits = new string((input ?? "").Where(c => char.IsDigit(c) || c == '+').ToArray());
        if (digits.StartsWith('0') && digits.Length == 11)
            digits = digits[1..];
        if (digits.Length == 10 && !digits.StartsWith('+'))
            digits = "+91" + digits;
        try
        {
            var n = Normalize(digits);
            return n.Length == 0 ? null : n;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
