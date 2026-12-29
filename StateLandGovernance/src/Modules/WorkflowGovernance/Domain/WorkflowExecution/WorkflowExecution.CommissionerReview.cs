namespace StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;

using System;
using System.Collections.Generic;
using System.Linq;
using StateLandGovernance.BuildingBlocks.Events;
using StateLandGovernance.WorkflowGovernance.Domain.Exceptions;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution.Events;

public sealed partial class WorkflowExecution
{
    /// <summary>The Commissioner review, open or released. Null when the case never went to review.</summary>
    public CommissionerReviewRecord? CommissionerReview { get; private set; }

    public bool HasReferralWithCorrelation(Guid correlationId) =>
        CommissionerReview?.Referrals.Any(r => r.CorrelationId == correlationId) == true;

    /// <summary>
    /// Sends the case to the Commissioner. Allowed from Active, AwaitingConsensus and ReadyForFinalDecision. A case that is already in
    /// review gets the new referral appended to the same review (exactly one review process). A completed case cannot be referred.
    /// </summary>
    public CommissionerReviewRecord ReferToCommissionerReview(string source, string referredBy, Guid? correlationId, Guid? stageId,
        string? reasonCode, string reason, IEnumerable<string>? evidenceReferences, DateTime at)
    {
        if (Status == WorkflowExecutionStatus.Completed) throw new InvalidWorkflowExecutionException("A completed workflow cannot be referred to the Commissioner.");
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(referredBy)) throw new InvalidWorkflowExecutionException("A referral needs its source and who referred it.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 2000 || reason.Any(char.IsControl))
            throw new InvalidWorkflowExecutionException("A referral reason of at most 2000 characters is required.");
        if (at.Kind != DateTimeKind.Utc) throw new InvalidWorkflowExecutionException("Referral time must be UTC.");
        if (correlationId is { } known && HasReferralWithCorrelation(known))
            return CommissionerReview!;   // idempotent: the same correlation id is never recorded twice
        var referral = new CommissionerReferral(Guid.NewGuid(), at, source.Trim(), referredBy.Trim(), correlationId, stageId,
            string.IsNullOrWhiteSpace(reasonCode) ? null : reasonCode.Trim(), reason.Trim(),
            (evidenceReferences ?? []).Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim()).Distinct(StringComparer.Ordinal).Take(50).ToArray());
        return AppendReferral(referral);
    }

    private CommissionerReviewRecord AppendReferral(CommissionerReferral referral)
    {
        var nextRevision = CalculateNextRevision(Revision);
        var statusBefore = Status;
        if (CommissionerReview is { IsOpen: true } open)
            CommissionerReview = open with { Referrals = [.. open.Referrals, referral] };
        else
            CommissionerReview = new CommissionerReviewRecord(Guid.NewGuid(), referral.ReferredAt, statusBefore, [referral]);
        Status = WorkflowExecutionStatus.CommissionerReview;
        Revision = nextRevision;
        _domainEvents.Add(new CommissionerReviewStarted(Guid.NewGuid(), referral.ReferredAt, Id, CommissionerReview!.Id, referral.Source,
            referral.ReferredBy, referral.StageId, referral.ReasonCode, referral.Reason, nextRevision));
        return CommissionerReview!;
    }

    /// <summary>Records a rejection-driven referral inside <see cref="RecordStageDecision"/>, where the revision is already advanced.</summary>
    private void StartReviewForRejection(WorkflowStageExecution stage, WorkflowStageDecision decision, WorkflowExecutionStatus statusBefore, DateTime at)
    {
        var basis = decision.RejectionBasis?.ToString() ?? "no basis recorded";
        var referral = new CommissionerReferral(Guid.NewGuid(), at, CommissionerReferralSources.StageRejection, $"officer:{decision.DecidingOfficerId:D}", null,
            stage.Definition.StageId.Value, decision.RejectionBasis?.ToString(), $"{stage.Definition.InstitutionCode.Value} rejected ({basis}): {decision.Reason}", []);
        CommissionerReview = CommissionerReview is { IsOpen: true } open
            ? open with { Referrals = [.. open.Referrals, referral] }
            : new CommissionerReviewRecord(Guid.NewGuid(), at, statusBefore, [referral]);
        _domainEvents.Add(new CommissionerReviewStarted(Guid.NewGuid(), at, Id, CommissionerReview!.Id, referral.Source, referral.ReferredBy,
            referral.StageId, referral.ReasonCode, referral.Reason, Revision));
    }

    /// <summary>
    /// The Commissioner releases the case: it returns to the status it had before review. A rejected stage stays rejected on record;
    /// the rejecting office must still revise it through the existing revision path before later stages can start.
    /// </summary>
    public void ReleaseFromCommissionerReview(int expectedRevision, Guid releasedBy, string reason, DateTime at)
    {
        if (Status != WorkflowExecutionStatus.CommissionerReview || CommissionerReview is not { IsOpen: true } review)
            throw new InvalidWorkflowExecutionException("The case is not in Commissioner review.");
        if (expectedRevision != Revision) throw new InvalidWorkflowExecutionException("Execution revision is stale.");
        if (releasedBy == Guid.Empty) throw new InvalidWorkflowExecutionException("Who released the case is required.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 2000 || reason.Any(char.IsControl))
            throw new InvalidWorkflowExecutionException("A release reason of at most 2000 characters is required.");
        if (at.Kind != DateTimeKind.Utc || at < review.StartedAt) throw new InvalidWorkflowExecutionException("Release time must be UTC and not precede the review.");
        var nextRevision = CalculateNextRevision(Revision);
        CommissionerReview = review with { ReleasedAt = at, ReleasedBy = releasedBy, ReleaseReason = reason.Trim() };
        Status = review.StatusBefore == WorkflowExecutionStatus.CommissionerReview ? WorkflowExecutionStatus.Active : review.StatusBefore;
        Revision = nextRevision;
        _domainEvents.Add(new CommissionerReviewReleased(Guid.NewGuid(), at, Id, review.Id, releasedBy, reason.Trim(), Status, nextRevision));
    }

    private bool RejectionBlocksALaterStage(WorkflowStageExecution stage, WorkflowStageDecisionOutcome outcome) =>
        _stages.Any(s => s.Definition.Prerequisites.Contains(stage.Definition.StageId) &&
            Definition.PrerequisiteGatePolicy?.Permits(s.Definition.StageId, outcome) == false);
}
