using System.Text.RegularExpressions;

namespace StateLandGovernance.Identity.Services;

public static partial class EmailAddressPolicy
{
    private static readonly Regex Pattern = MyRegex();

    public static string? Validate(string? email)
    {
        var trimmed = (email ?? "").Trim();
        if (trimmed.Length < 5 || trimmed.Length > 256) return "Enter a valid email address.";
        if (!Pattern.IsMatch(trimmed)) return "Enter a valid email address.";
        return null;
    }

    public static string Normalize(string email) => email.Trim().ToLowerInvariant();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant | RegexOptions.Compiled)]
    private static partial Regex MyRegex();
}