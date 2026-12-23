namespace StateLandGovernance.Identity.Security;

public static class PasswordPolicy
{
    public const int MinLength = 12;
    public const int MaxLength = 128;

    private static readonly HashSet<string> Denied = new(StringComparer.OrdinalIgnoreCase)
    {
        "password1234", "123456789012", "qwertyuiop12", "administrator", "letmein12345", "welcome12345", "changeme1234",
    };

    /// <summary>Returns null when acceptable, otherwise a short reason that never echoes the password.</summary>
    public static string? Validate(string? password, string? username = null)
    {
        if (string.IsNullOrEmpty(password)) return "A password is required.";
        if (password.Length < MinLength) return $"The password must be at least {MinLength} characters.";
        if (password.Length > MaxLength) return $"The password must be at most {MaxLength} characters.";
        if (password.Any(char.IsControl)) return "The password contains control characters.";
        if (!string.IsNullOrWhiteSpace(username) && password.Contains(username, StringComparison.OrdinalIgnoreCase))
            return "The password must not contain the username.";
        if (Denied.Contains(password)) return "That password is too common.";
        if (password.Distinct().Count() < 5) return "The password is too repetitive.";
        return null;
    }
}
