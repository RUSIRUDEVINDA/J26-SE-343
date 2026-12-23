using System.Security.Cryptography;

namespace StateLandGovernance.Identity.Security;

public enum PasswordVerification { Failed, Ok, OkNeedsUpgrade }

/// <summary>
/// Versioned format: <c>pbkdf2-sha256$&lt;iterations&gt;$&lt;salt b64&gt;$&lt;hash b64&gt;</c>.
/// Hashes from the legacy dev accounts (100,000 iterations, 16-byte salt, 32-byte hash) are the same algorithm,
/// so they verify as-is and report <see cref="PasswordVerification.OkNeedsUpgrade"/>.
/// </summary>
public static class PasswordHasher
{
    public const string Algorithm = "pbkdf2-sha256";
    public const int CurrentIterations = 600_000;
    public const int LegacyIterations = 100_000;
    public const int MaxAcceptedIterations = 5_000_000;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    public static string Hash(string password, int iterations = CurrentIterations)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        return Format(iterations, salt, Derive(password, salt, iterations));
    }

    /// <summary>Wraps an existing legacy salt/hash pair (both base64) in the versioned format. No re-hash.</summary>
    public static string FromLegacy(string saltBase64, string hashBase64) =>
        $"{Algorithm}${LegacyIterations}${saltBase64}${hashBase64}";

    public static PasswordVerification Verify(string password, string? stored)
    {
        if (password is null || !TryParse(stored, out var iterations, out var salt, out var expected))
            return PasswordVerification.Failed;
        var actual = Derive(password, salt, iterations);
        if (!CryptographicOperations.FixedTimeEquals(actual, expected)) return PasswordVerification.Failed;
        return iterations < CurrentIterations ? PasswordVerification.OkNeedsUpgrade : PasswordVerification.Ok;
    }

    /// <summary>A throw-away hash used so unknown usernames cost the same as known ones.</summary>
    public static string CreateDummy() => Hash("dummy-" + Guid.NewGuid().ToString("N"));

    public static bool TryParse(string? stored, out int iterations, out byte[] salt, out byte[] hash)
    {
        iterations = 0; salt = Array.Empty<byte>(); hash = Array.Empty<byte>();
        if (string.IsNullOrEmpty(stored)) return false;
        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != Algorithm) return false;
        if (!int.TryParse(parts[1], out iterations) || iterations < 1 || iterations > MaxAcceptedIterations) return false;
        try { salt = Convert.FromBase64String(parts[2]); hash = Convert.FromBase64String(parts[3]); }
        catch (FormatException) { return false; }
        return salt.Length >= 8 && hash.Length >= 16;
    }

    private static byte[] Derive(string password, byte[] salt, int iterations, int length = HashBytes) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, length);

    private static string Format(int iterations, byte[] salt, byte[] hash) =>
        $"{Algorithm}${iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
}
