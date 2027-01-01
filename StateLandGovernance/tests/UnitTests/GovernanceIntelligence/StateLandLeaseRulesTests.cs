using System;
using System.Linq;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;
using Xunit;

namespace StateLandGovernance.UnitTests.GovernanceIntelligence;

public sealed class StateLandLeaseRulesTests
{
    private const decimal TwelveAcres = 4.85622770688m;
    private const decimal TwoAcres = 0.809m;

    private static string Status(StateLandLeaseFactsDto? facts, string code, decimal hectares = TwoAcres, int years = 15) =>
        StateLandLeaseRules.Evaluate(facts, hectares, years).Single(f => f.ItemName == code).Status;

    [Fact]
    public void NothingSupplied_IsNeverCompliantExceptTheVerifiedTerm()
    {
        var findings = StateLandLeaseRules.Evaluate(null, TwelveAcres, 15);

        Assert.Equal(6, findings.Count);
        Assert.All(findings, f => Assert.False(f.IsBlocking));
        Assert.All(findings.Where(f => f.ItemName != "LEASE-TERM-001"), f => Assert.Equal("InsufficientInformation", f.Status));
        Assert.Equal("Compliant", findings.Single(f => f.ItemName == "LEASE-TERM-001").Status);
    }

    [Theory]
    [InlineData("Individual", true, 35, null, "Compliant")]
    [InlineData("Individual", true, 17, false, "RequiresReview")]
    [InlineData("Individual", false, 35, false, "RequiresReview")]
    [InlineData("Individual", false, 35, null, "InsufficientInformation")]
    [InlineData("Individual", true, null, null, "InsufficientInformation")]
    [InlineData("Society", true, null, null, "Compliant")]
    [InlineData(null, true, 35, null, "InsufficientInformation")]
    public void Eligibility(string? type, bool? citizen, int? age, bool? other, string expected) =>
        Assert.Equal(expected, Status(new(type, citizen, age, other), "LEASE-ELIG-001"));

    [Fact]
    public void DocumentsDependOnTheApplicantType()
    {
        var company = new StateLandLeaseFactsDto("PrivateCompany", SuppliedDocuments: ["ApplicationLetter", "CertificateOfRegistration", "DirectorParticulars"]);

        Assert.Equal("RequiresReview", Status(company, "LEASE-DOC-001"));
        Assert.Contains("ProjectReport", StateLandLeaseRules.Evaluate(company, TwoAcres, 15).Single(f => f.ItemName == "LEASE-DOC-001").Details);
        Assert.Equal("Compliant", Status(new("Individual", SuppliedDocuments: ["ApplicationLetter"]), "LEASE-DOC-001"));
        Assert.Equal("NotApplicable", Status(company, "LEASE-LIMIT-001"));
    }

    [Fact]
    public void SecretaryRecommendationAppliesOnlyAboveFiveAcres()
    {
        Assert.Equal("NotApplicable", Status(new(SecretaryRecommendationRecorded: false), "LEASE-EXT-001", TwoAcres));
        Assert.Equal("RequiresReview", Status(new(SecretaryRecommendationRecorded: false), "LEASE-EXT-001", TwelveAcres));
        Assert.Equal("Compliant", Status(new(SecretaryRecommendationRecorded: true), "LEASE-EXT-001", TwelveAcres));
    }

    [Theory]
    [InlineData(1995, 6, 14, "Compliant")]
    [InlineData(1995, 6, 15, "RequiresReview")]
    public void EncroachmentCutOffIsStrict(int year, int month, int day, string expected) =>
        Assert.Equal(expected, Status(new(ApplyingOnEncroachmentBasis: true, PossessionSince: new DateOnly(year, month, day)), "LEASE-ENC-001"));

    [Fact]
    public void TermAboveThirtyYearsNeedsRecordedApproval()
    {
        Assert.Equal("Compliant", Status(null, "LEASE-TERM-001", years: 30));
        Assert.Equal("InsufficientInformation", Status(null, "LEASE-TERM-001", years: 31));
        Assert.Equal("RequiresReview", Status(new(LongTermApprovalRecorded: false), "LEASE-TERM-001", years: 31));
        Assert.Equal("Compliant", Status(new(LongTermApprovalRecorded: true), "LEASE-TERM-001", years: 31));
    }
}
