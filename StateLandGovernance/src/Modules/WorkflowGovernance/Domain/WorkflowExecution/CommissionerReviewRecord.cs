namespace StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;

public static class CommissionerReferralSources
{
    public const string StageRejection = "StageRejection";
    public const string EarlyGovernanceReferral = "EarlyGovernanceReferral";
    /// <summary>C3's own decision on a current C4 screening assessment: non-compliant, needs review, or conditions.</summary>
    public const string ScreeningDecision = "ScreeningDecision";
}

/// <summary>One reason the case was sent to the Commissioner. Appended, never edited: this is the audit trail of the review.</summary>
public sealed record CommissionerReferral(Guid Id, DateTime ReferredAt, string Source, string ReferredBy, Guid? CorrelationId,
    Guid? StageId, string? ReasonCode, string Reason, IReadOnlyList<string> EvidenceReferences);

/// <summary>The Commissioner review of one execution. Open until the Commissioner releases the case.</summary>
public sealed record CommissionerReviewRecord(Guid Id, DateTime StartedAt, WorkflowExecutionStatus StatusBefore, IReadOnlyList<CommissionerReferral> Referrals,
    DateTime? ReleasedAt = null, Guid? ReleasedBy = null, string? ReleaseReason = null)
{
    public bool IsOpen => ReleasedAt is null;
    public string ProcessReference => $"commissioner-review:{Id:D}";
}
