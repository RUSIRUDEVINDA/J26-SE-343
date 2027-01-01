namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;

public sealed class AcceptedCorrectionResolutionTests
{
    [Fact]
    public void Apply_MovesOnlyAcceptedMatchingRequirementsToSatisfied()
    {
        var first = Requirement("FIRST", 1);
        var second = Requirement("SECOND", 2);
        var assessment = new ProposalContentAssessmentDto(
            Guid.NewGuid(), Guid.NewGuid(),
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SHA256", "abc", "T", "1", DateTime.UtcNow, null),
            new("T", "1", "Test", "TEST", "Active", "digest", [first, second]),
            "Incomplete", [], [first, second], [], [], [], [], [], true, Guid.NewGuid(), DateTime.UtcNow,
            "confirmed", null, null, null, null, 1);
        var records = new[]
        {
            new CorrectionRecord { Purpose = "Correction", RequiredAction = "ReviseProposal",
                Status = "AcceptedAwaitingReassessment", SectionId = "FIRST" },
            new CorrectionRecord { Purpose = "Correction", RequiredAction = "ReviseProposal",
                Status = "SubmittedAwaitingReview", SectionId = "SECOND" }
        };

        var effective = AcceptedCorrectionResolution.Apply(assessment, AcceptedCorrectionResolution.SectionIds(records));

        Assert.Equal(["FIRST"], effective.SatisfiedMandatory.Select(item => item.Id));
        Assert.Equal(["SECOND"], effective.MissingMandatory.Select(item => item.Id));
        Assert.Equal("Incomplete", effective.Outcome);
        Assert.Equal(2, assessment.MissingMandatory.Count);
    }

    private static ProposalContentRequirementDto Requirement(string id, int order) =>
        new(id, "Section", id, true, "T", "1", "TEST", order, null);
}
