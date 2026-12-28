namespace StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;

/// <summary>
/// What a rejection does to the case. Development assumption, pending owner confirmation: a rejection that would block a later stage
/// stops the next stage and moves the case to Commissioner review instead of leaving it blocked with no owner. Change the values
/// below to change the policy; nothing else reads a hard-coded rule.
/// </summary>
public static class WorkflowRejectionPolicy
{
    /// <summary>A strict rejection that blocks a later stage moves the case to Commissioner review.</summary>
    public const bool StrictRejectionMovesCaseToCommissionerReview = true;

    /// <summary>An advisory rejection that blocks a later stage moves the case to Commissioner review. Set to false to keep the old blocking behaviour for advisory rejections.</summary>
    public const bool AdvisoryRejectionMovesCaseToCommissionerReview = true;

    /// <summary>A rejection that carries no basis (stored before the basis existed) is treated as strict.</summary>
    public const bool MissingBasisIsTreatedAsStrict = true;

    /// <summary>Stage codes whose rejection never moves the case to review (they keep today's behaviour). Empty by default.</summary>
    public static readonly IReadOnlySet<string> StagesExemptFromCommissionerReview = new HashSet<string>(StringComparer.Ordinal);

    public static bool MovesCaseToCommissionerReview(RejectionBasis? basis, string stageCode)
    {
        if (StagesExemptFromCommissionerReview.Contains(stageCode)) return false;
        var effective = basis ?? (MissingBasisIsTreatedAsStrict ? RejectionBasis.Strict : RejectionBasis.Advisory);
        return effective == RejectionBasis.Strict ? StrictRejectionMovesCaseToCommissionerReview : AdvisoryRejectionMovesCaseToCommissionerReview;
    }
}
