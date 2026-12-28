using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;

namespace StateLandGovernance.GovernanceIntelligence.Application.OfficerFlows;

/// <summary>A yes/no answer. A null value means "not checked", which is never treated as "no".</summary>
public sealed record EvidenceAnswer(bool? Value, string? Source);

/// <summary>A list is only evidence of absence when the officer states that it was checked.</summary>
public sealed record EvidenceList<T>(bool Checked, IReadOnlyList<T>? Items, string? Source);

public sealed record CaseEvidenceReviewInput(
    int ExpectedRevision,
    EvidenceAnswer LegalDispute,
    EvidenceAnswer UnauthorizedOccupation,
    EvidenceAnswer Objection,
    EvidenceAnswer FamilyOrInheritanceClaim,
    EvidenceAnswer PriorActivity,
    EvidenceList<ScreeningComplaintEvidenceDto> Complaints,
    EvidenceList<C1AdjacentLeaseEvidenceDto> AdjacentLeases,
    EvidenceList<C1SpatialConstraintItemDto> SpatialConstraints);

public sealed record CaseEvidenceReview(Guid Id, Guid CaseId, Guid ParcelId, int Revision, Guid ReviewerActorId,
    DateTimeOffset CreatedAtUtc, CaseEvidenceReviewInput Input, string Sha256);

public interface ICaseEvidenceReviewStore
{
    Task<CaseEvidenceReview?> ReadLatestAsync(Guid caseId, Guid parcelId, CancellationToken ct);
    Task<CaseEvidenceReview> AppendAsync(Guid caseId, Guid parcelId, Guid reviewerActorId, CaseEvidenceReviewInput input, CancellationToken ct);
}

/// <summary>The officer's expected revision is no longer the latest one.</summary>
public sealed class CaseEvidenceReviewConflictException : Exception;

public static class CaseEvidenceReviewRules
{
    private const int MaxItems = 50;

    public static CaseEvidenceReviewInput Validate(CaseEvidenceReviewInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        foreach (var (name, answer) in Answers(input))
        {
            if (answer is null) throw new ArgumentException($"{name} is required, even when it is not checked.");
            if (answer.Value.HasValue) RequireSource(name, answer.Source);
        }
        foreach (var (name, isChecked, count, source) in Lists(input))
        {
            if (count > MaxItems) throw new ArgumentException($"{name} holds more than {MaxItems} entries.");
            if (!isChecked && count > 0) throw new ArgumentException($"{name} has entries but is not marked as checked.");
            if (isChecked) RequireSource(name, source);
        }
        return input;
    }

    /// <summary>Items still unanswered. Screening stays blocked while any remain.</summary>
    public static IReadOnlyList<string> Missing(CaseEvidenceReviewInput input) =>
        Answers(input).Where(a => a.Answer?.Value is null).Select(a => a.Name)
            .Concat(Lists(input).Where(l => !l.Checked).Select(l => l.Name))
            .ToList();

    public static IEnumerable<(string Name, EvidenceAnswer Answer)> Answers(CaseEvidenceReviewInput i) =>
    [
        ("Legal dispute", i.LegalDispute), ("Unauthorised occupation", i.UnauthorizedOccupation), ("Objection", i.Objection),
        ("Family or inheritance claim", i.FamilyOrInheritanceClaim), ("Documented prior activity", i.PriorActivity)
    ];

    public static IEnumerable<(string Name, bool Checked, int Count, string? Source)> Lists(CaseEvidenceReviewInput i) =>
    [
        ("Complaints", i.Complaints?.Checked == true, i.Complaints?.Items?.Count ?? 0, i.Complaints?.Source),
        ("Adjacent leases", i.AdjacentLeases?.Checked == true, i.AdjacentLeases?.Items?.Count ?? 0, i.AdjacentLeases?.Source),
        ("Spatial constraints", i.SpatialConstraints?.Checked == true, i.SpatialConstraints?.Items?.Count ?? 0, i.SpatialConstraints?.Source)
    ];

    private static void RequireSource(string name, string? source)
    {
        var text = source?.Trim() ?? "";
        if (text.Length is < 5 or > 500 || text.Any(char.IsControl))
            throw new ArgumentException($"{name} needs a source reference of 5 to 500 characters.");
    }
}
