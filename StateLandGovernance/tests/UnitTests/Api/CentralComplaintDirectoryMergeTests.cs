using StateLandGovernance.Api.Security;
using StateLandGovernance.GovernanceIntelligence.Application.Complaints;
using Xunit;

namespace StateLandGovernance.UnitTests.Api;

/// <summary>Pure merge rules for identity-store users in the C4 complaint officer directory.</summary>
public sealed class CentralComplaintDirectoryMergeTests
{
    private static readonly Guid Legacy = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Identity = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static Dictionary<Guid, (string Role, string Institution)> LegacyProfiles() =>
        new() { [Legacy] = ("Officer", "DS") };

    [Fact]
    public void NoIdentityUsers_LeavesLegacyProfilesUnchanged()
    {
        var merged = CentralComplaintDirectory.MergeProfiles(LegacyProfiles(), []);
        Assert.Single(merged);
        Assert.Equal(("Officer", "DS"), merged[Legacy]);
    }

    [Fact]
    public void IdentityDsOfficer_IsAddedAlongsideLegacy()
    {
        var merged = CentralComplaintDirectory.MergeProfiles(LegacyProfiles(), [(Identity, "Officer", "DS")]);
        Assert.Equal(2, merged.Count);
        Assert.Equal(("Officer", "DS"), merged[Identity]);
    }

    [Fact]
    public void IdentityCommissioner_IsRecognisedByRoleAndInstitution()
    {
        var merged = CentralComplaintDirectory.MergeProfiles(LegacyProfiles(), [(Identity, "Officer", "COMMISSIONER")]);
        Assert.Equal(("Officer", "COMMISSIONER"), merged[Identity]);
    }

    [Fact]
    public void IdentityUserWithoutInstitution_GetsAnEmptyInstitution_NotAnOfficerPrivilege()
    {
        var merged = CentralComplaintDirectory.MergeProfiles(LegacyProfiles(), [(Identity, "Officer", null)]);
        Assert.Equal(("Officer", ""), merged[Identity]);
        Assert.NotEqual("DS", merged[Identity].Institution);
    }

    [Fact]
    public void SameActorWithSameProfile_IsAccepted()
    {
        var merged = CentralComplaintDirectory.MergeProfiles(LegacyProfiles(), [(Legacy, "Officer", "DS")]);
        Assert.Single(merged);
    }

    [Theory]
    [InlineData("Officer", "COMMISSIONER")]
    [InlineData("Applicant", "DS")]
    public void SameActorWithDifferentProfile_FailsClosed(string role, string institution)
    {
        Assert.Throws<CentralComplaintUnavailableException>(() =>
            CentralComplaintDirectory.MergeProfiles(LegacyProfiles(), [(Legacy, role, institution)]));
    }

    [Fact]
    public void MergeDoesNotMutateTheLegacyProfiles()
    {
        var legacy = LegacyProfiles();
        _ = CentralComplaintDirectory.MergeProfiles(legacy, [(Identity, "Officer", "DS")]);
        Assert.Single(legacy);
    }
}
