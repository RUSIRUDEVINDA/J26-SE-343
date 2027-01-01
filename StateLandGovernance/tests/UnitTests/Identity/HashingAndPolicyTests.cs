using System.Security.Cryptography;
using StateLandGovernance.Identity.Security;

namespace StateLandGovernance.UnitTests.Identity;

public sealed class HashingAndPolicyTests
{
    [Fact]
    public void Hash_UsesVersionedFormat_WithCurrentIterationsAndRandomSalt()
    {
        var a = PasswordHasher.Hash("a long enough password");
        var b = PasswordHasher.Hash("a long enough password");
        Assert.StartsWith("pbkdf2-sha256$600000$", a);
        Assert.NotEqual(a, b);
        Assert.True(PasswordHasher.TryParse(a, out var iterations, out var salt, out var hash));
        Assert.Equal(600_000, iterations); Assert.Equal(16, salt.Length); Assert.Equal(32, hash.Length);
    }

    [Fact]
    public void Verify_AcceptsRightPassword_RejectsWrongAndMalformed()
    {
        var stored = PasswordHasher.Hash("a long enough password");
        Assert.Equal(PasswordVerification.Ok, PasswordHasher.Verify("a long enough password", stored));
        Assert.Equal(PasswordVerification.Failed, PasswordHasher.Verify("A long enough password", stored));
        Assert.Equal(PasswordVerification.Failed, PasswordHasher.Verify("x", null));
        Assert.Equal(PasswordVerification.Failed, PasswordHasher.Verify("x", "garbage"));
        Assert.Equal(PasswordVerification.Failed, PasswordHasher.Verify("x", "pbkdf2-sha256$999999999$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="));
    }

    [Fact]
    public void LegacyHundredThousandIterationHash_VerifiesAndReportsUpgrade()
    {
        // The legacy dev-account scheme: PBKDF2-SHA256, 100,000 iterations, 16-byte salt, 32-byte hash.
        var salt = RandomNumberGenerator.GetBytes(16);
        var legacy = Rfc2898DeriveBytes.Pbkdf2("legacy password value", salt, 100_000, HashAlgorithmName.SHA256, 32);
        var stored = PasswordHasher.FromLegacy(Convert.ToBase64String(salt), Convert.ToBase64String(legacy));
        Assert.Equal(PasswordVerification.OkNeedsUpgrade, PasswordHasher.Verify("legacy password value", stored));
        Assert.Equal(PasswordVerification.Failed, PasswordHasher.Verify("another password value", stored));
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 120)]
    public void Lockout_DoublesOnRepeat(int level, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), LockoutPolicy.DurationFor(level));

    [Fact]
    public void Lockout_IsCappedAtOneDay() => Assert.Equal(TimeSpan.FromHours(24), LockoutPolicy.DurationFor(15));

    [Theory]
    [InlineData(null, false)]
    [InlineData("short", false)] // 5 characters
    [InlineData("abc12x", true)] // minimum length
    [InlineData("password1234", false)]
    [InlineData("aaaaaaaaaaaaaaaa", false)]
    [InlineData("a perfectly fine passphrase", true)]
    public void PasswordPolicy_Enforced(string? password, bool ok) => Assert.Equal(ok, PasswordPolicy.Validate(password) == null);

    [Fact]
    public void PasswordPolicy_RejectsPasswordContainingUsername() =>
        Assert.NotNull(PasswordPolicy.Validate("my-ds.officer-password", "ds.officer"));

    [Fact]
    public void Defaults_AreSafe()
    {
        var o = new StateLandGovernance.Identity.Services.IdentityOptions();
        Assert.Equal(StateLandGovernance.Identity.Services.IdentityMode.Legacy, o.Mode);
        Assert.Equal(15, o.AccessTokenMinutes);
        Assert.Equal(new[] { "http://localhost:3000" }, o.AllowedOrigins);
    }
}
