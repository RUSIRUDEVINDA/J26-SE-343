namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>
/// Projects officer-accepted, section-specific applicant corrections over an immutable
/// proposal assessment. The source assessment is never rewritten; the correction
/// records remain the audit evidence for each resolved requirement.
/// </summary>
public static class AcceptedCorrectionResolution
{
    public static IReadOnlySet<string> SectionIds(IEnumerable<CorrectionRecord> records) => records
        .Where(record => record.Purpose == "Correction"
            && record.RequiredAction == "ReviseProposal"
            && record.Status == "AcceptedAwaitingReassessment"
            && !string.IsNullOrWhiteSpace(record.SectionId))
        .Select(record => record.SectionId!)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static ProposalContentAssessmentDto Apply(
        ProposalContentAssessmentDto assessment,
        IReadOnlySet<string> acceptedSectionIds)
    {
        if (acceptedSectionIds.Count == 0) return assessment;

        var resolved = assessment.MissingMandatory
            .Concat(assessment.ReviewRequiredMandatory)
            .Where(requirement => acceptedSectionIds.Contains(requirement.Id))
            .ToList();
        if (resolved.Count == 0) return assessment;

        var satisfied = assessment.SatisfiedMandatory
            .Concat(resolved)
            .DistinctBy(requirement => requirement.Id, StringComparer.OrdinalIgnoreCase)
            .OrderBy(requirement => requirement.OrderIndex)
            .ToList();
        var missing = assessment.MissingMandatory
            .Where(requirement => !acceptedSectionIds.Contains(requirement.Id))
            .ToList();
        var reviewRequired = assessment.ReviewRequiredMandatory
            .Where(requirement => !acceptedSectionIds.Contains(requirement.Id))
            .ToList();
        var outcome = missing.Count == 0 && reviewRequired.Count == 0 ? "Complete" : assessment.Outcome;
        var explanations = assessment.Explanations
            .Concat(resolved.Select(requirement =>
                $"{requirement.DisplayName} was resolved by an applicant correction accepted by an officer."))
            .ToList();

        return assessment with
        {
            Outcome = outcome,
            SatisfiedMandatory = satisfied,
            MissingMandatory = missing,
            ReviewRequiredMandatory = reviewRequired,
            Explanations = explanations
        };
    }
}
