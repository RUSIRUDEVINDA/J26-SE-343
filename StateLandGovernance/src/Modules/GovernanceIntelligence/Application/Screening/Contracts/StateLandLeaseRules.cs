using System;
using System.Collections.Generic;
using System.Linq;
using StateLandGovernance.GovernanceIntelligence.Application.DTOs;

namespace StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;

/// <summary>Lease application facts. Null means not supplied, never "no".</summary>
public sealed record StateLandLeaseFactsDto(
    string? ApplicantType = null,
    bool? SriLankanCitizen = null,
    int? ApplicantAgeYears = null,
    bool? OtherEligibleCategory = null,
    IReadOnlyList<string>? SuppliedDocuments = null,
    bool? FiftyAcreAffidavitSupplied = null,
    bool? SecretaryRecommendationRecorded = null,
    bool? ApplyingOnEncroachmentBasis = null,
    DateOnly? PossessionSince = null,
    bool? LongTermApprovalRecorded = null);

/// <summary>
/// Advisory state land lease checks. None blocks a case and none is an institutional decision. All except the lease term
/// come from an undated, unverified copy of a lease service description; rent and premium rules are deliberately absent
/// because that copy conflicts with the Regulation 21(2) rates recorded elsewhere in this system.
/// </summary>
public static class StateLandLeaseRules
{
    public const string RuleSetVersion = "state_land_lease_rules_v1";
    public const string ServiceDescriptionSource = "Unverified copy (undated): State land on lease basis, service description";
    public const string TermSource = "State Land Regulation 21(2) lease notices: standard 30-year term";

    public const string Compliant = "Compliant";
    public const string RequiresReview = "RequiresReview";
    public const string Insufficient = "InsufficientInformation";
    public const string NotApplicable = "NotApplicable";

    private const decimal AcresPerHectare = 2.4710538147m;
    private static readonly DateOnly EncroachmentCutOff = new(1995, 6, 15);

    private static readonly Dictionary<string, string[]> RequiredDocuments = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Individual"] = ["ApplicationLetter"],
        ["Society"] = ["ApplicationLetter", "CertificateOfRegistration", "Constitution"],
        ["Corporation"] = ["ApplicationLetter", "DirectorParticulars"],
        ["PrivateCompany"] = ["ApplicationLetter", "CertificateOfRegistration", "DirectorParticulars", "ProjectReport"],
    };

    public static IReadOnlyList<ConsolidatedFindingDto> Evaluate(StateLandLeaseFactsDto? facts, decimal extentHectares, int leaseYears)
    {
        facts ??= new StateLandLeaseFactsDto();
        return
        [
            Eligibility(facts),
            Documents(facts),
            LandLimit(facts),
            Extent(facts, extentHectares),
            Encroachment(facts),
            Term(facts, leaseYears),
        ];
    }

    private static ConsolidatedFindingDto Eligibility(StateLandLeaseFactsDto f)
    {
        const string requirement = "A Sri Lankan citizen aged 18 or over, an institution of Sri Lankan citizens, or another listed category.";
        var individual = Is(f.ApplicantType, "Individual");
        var meetsBase = f.SriLankanCitizen == true && (!individual || f.ApplicantAgeYears >= 18);
        if (f.OtherEligibleCategory == true || (Known(f.ApplicantType) && meetsBase))
            return Finding("LEASE-ELIG-001", Compliant, "The supplied facts meet a listed eligibility category.", requirement);
        var failsBase = f.SriLankanCitizen == false || (individual && f.ApplicantAgeYears < 18);
        return failsBase && f.OtherEligibleCategory == false
            ? Finding("LEASE-ELIG-001", RequiresReview, "No listed eligibility category is met by the supplied facts.", requirement)
            : Finding("LEASE-ELIG-001", Insufficient, "Applicant type, citizenship, age or other category is not supplied.", requirement);
    }

    private static ConsolidatedFindingDto Documents(StateLandLeaseFactsDto f)
    {
        const string requirement = "The document set for the applicant type.";
        if (!Known(f.ApplicantType) || f.SuppliedDocuments is null)
            return Finding("LEASE-DOC-001", Insufficient, "Applicant type or the list of supplied documents is not supplied.", requirement);
        var missing = RequiredDocuments[f.ApplicantType!].Except(f.SuppliedDocuments, StringComparer.OrdinalIgnoreCase).ToList();
        return missing.Count == 0
            ? Finding("LEASE-DOC-001", Compliant, "The required documents are listed as supplied; their content is not checked.", requirement)
            : Finding("LEASE-DOC-001", RequiresReview, "Not listed as supplied: " + string.Join(", ", missing) + ".", requirement);
    }

    private static ConsolidatedFindingDto LandLimit(StateLandLeaseFactsDto f)
    {
        const string requirement = "An individual supplies the affidavit on the 50-acre landholding limit.";
        if (!Known(f.ApplicantType))
            return Finding("LEASE-LIMIT-001", Insufficient, "Applicant type is not supplied.", requirement);
        if (!Is(f.ApplicantType, "Individual"))
            return Finding("LEASE-LIMIT-001", NotApplicable, "The affidavit is listed for individual applicants only.", requirement);
        return f.FiftyAcreAffidavitSupplied switch
        {
            true => Finding("LEASE-LIMIT-001", Compliant, "The affidavit is listed as supplied.", requirement),
            false => Finding("LEASE-LIMIT-001", RequiresReview, "The affidavit has not been supplied.", requirement),
            null => Finding("LEASE-LIMIT-001", Insufficient, "Whether the affidavit was supplied is not recorded.", requirement),
        };
    }

    private static ConsolidatedFindingDto Extent(StateLandLeaseFactsDto f, decimal extentHectares)
    {
        const string requirement = "Above 5 acres, the Ministry Secretary's recommendation is obtained before the Minister's approval.";
        var acres = Math.Round(extentHectares * AcresPerHectare, 2);
        if (acres <= 5m)
            return Finding("LEASE-EXT-001", NotApplicable, $"The verified extent is {acres} acres.", requirement);
        return f.SecretaryRecommendationRecorded switch
        {
            true => Finding("LEASE-EXT-001", Compliant, $"The verified extent is {acres} acres and the recommendation is recorded.", requirement),
            false => Finding("LEASE-EXT-001", RequiresReview, $"The verified extent is {acres} acres and no recommendation is recorded yet.", requirement),
            null => Finding("LEASE-EXT-001", Insufficient, $"The verified extent is {acres} acres; the recommendation status is not supplied.", requirement),
        };
    }

    private static ConsolidatedFindingDto Encroachment(StateLandLeaseFactsDto f)
    {
        const string requirement = "An application based on encroachment needs possession from before 15-06-1995.";
        if (f.ApplyingOnEncroachmentBasis == false)
            return Finding("LEASE-ENC-001", NotApplicable, "The application is not on an encroachment basis.", requirement);
        if (f.ApplyingOnEncroachmentBasis is null || f.PossessionSince is null)
            return Finding("LEASE-ENC-001", Insufficient, "The application basis or the start of possession is not supplied.", requirement);
        return f.PossessionSince < EncroachmentCutOff
            ? Finding("LEASE-ENC-001", Compliant, $"Possession is recorded from {f.PossessionSince:yyyy-MM-dd}.", requirement)
            : Finding("LEASE-ENC-001", RequiresReview, $"Possession is recorded from {f.PossessionSince:yyyy-MM-dd}, not before the cut-off.", requirement);
    }

    private static ConsolidatedFindingDto Term(StateLandLeaseFactsDto f, int leaseYears)
    {
        const string requirement = "A term longer than 30 years needs explicit approval.";
        if (leaseYears <= 0)
            return Finding("LEASE-TERM-001", Insufficient, "The lease term is not supplied.", requirement, TermSource);
        if (leaseYears <= 30 || f.LongTermApprovalRecorded == true)
            return Finding("LEASE-TERM-001", Compliant, $"Requested term: {leaseYears} years.", requirement, TermSource);
        return Finding("LEASE-TERM-001", f.LongTermApprovalRecorded is null ? Insufficient : RequiresReview,
            $"Requested term: {leaseYears} years, with no approval recorded.", requirement, TermSource);
    }

    private static bool Is(string? value, string expected) => string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
    private static bool Known(string? applicantType) => applicantType != null && RequiredDocuments.ContainsKey(applicantType);

    private static ConsolidatedFindingDto Finding(string code, string status, string details, string requirement, string source = ServiceDescriptionSource) =>
        new("Regulatory", code, status, details, IsBlocking: false, RequiresHumanReview: status is RequiresReview or Insufficient,
            EvidenceReference: requirement, SourceAuthorityOrRule: $"{source} ({RuleSetVersion})");
}
