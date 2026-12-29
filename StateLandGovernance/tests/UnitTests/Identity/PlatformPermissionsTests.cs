using StateLandGovernance.Identity.Domain;

namespace StateLandGovernance.UnitTests.Identity;

public sealed class PlatformPermissionsTests
{
    [Fact]
    public void Admin_implies_all_catalog_entries()
    {
        Assert.True(PlatformPermissions.ImpliesAll(PlatformPermissions.Admin));
        foreach (var permission in PlatformPermissions.All)
            Assert.True(PlatformPermissions.IsValid(permission));
    }

    [Fact]
    public void Applicant_defaults_are_valid()
    {
        foreach (var permission in PlatformPermissions.ApplicantSignUpDefaults)
            Assert.Contains(permission, PlatformPermissions.All);
    }
}