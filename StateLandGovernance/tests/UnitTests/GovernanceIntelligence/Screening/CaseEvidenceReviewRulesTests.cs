using StateLandGovernance.GovernanceIntelligence.Application.OfficerFlows;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;
using Xunit;

namespace StateLandGovernance.UnitTests.GovernanceIntelligence.Screening;

public class CaseEvidenceReviewRulesTests
{
    private static readonly EvidenceAnswer No = new(false, "Register checked");
    private static readonly EvidenceAnswer NotChecked = new(null, null);

    private static CaseEvidenceReviewInput Complete() => new(0, No, No, No, No, No,
        new EvidenceList<ScreeningComplaintEvidenceDto>(true, [], "Complaint file"),
        new EvidenceList<C1AdjacentLeaseEvidenceDto>(true, [], "Lease register"),
        new EvidenceList<C1SpatialConstraintItemDto>(true, [], "Survey plan"));

    [Fact]
    public void A_fully_checked_review_has_nothing_missing() =>
        Assert.Empty(CaseEvidenceReviewRules.Missing(CaseEvidenceReviewRules.Validate(Complete())));

    [Fact]
    public void Unchecked_items_stay_missing()
    {
        var input = Complete() with { LegalDispute = NotChecked, Complaints = new(false, null, null) };

        Assert.Equal(["Legal dispute", "Complaints"], CaseEvidenceReviewRules.Missing(CaseEvidenceReviewRules.Validate(input)));
    }

    [Fact]
    public void An_answer_without_a_source_is_rejected() =>
        Assert.Throws<ArgumentException>(() => CaseEvidenceReviewRules.Validate(Complete() with { Objection = new(false, " ") }));

    [Fact]
    public void Entries_in_an_unchecked_list_are_rejected()
    {
        var entry = new ScreeningComplaintEvidenceDto("C-1", "Boundary", "Summary", "Unverified", DateTimeOffset.UnixEpoch);

        Assert.Throws<ArgumentException>(() => CaseEvidenceReviewRules.Validate(Complete() with { Complaints = new(false, [entry], "File") }));
    }
}
