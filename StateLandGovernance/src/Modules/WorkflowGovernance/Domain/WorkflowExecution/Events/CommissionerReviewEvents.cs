namespace StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution.Events;

using System;
using StateLandGovernance.BuildingBlocks.Events;

public sealed class CommissionerReviewStarted(Guid eventId, DateTime occurredOn, WorkflowExecutionId executionId, Guid reviewId, string source,
    string referredBy, Guid? stageId, string? reasonCode, string reason, int executionRevision) : IDomainEvent
{
    public Guid EventId { get; } = eventId;
    public DateTime OccurredOn { get; } = occurredOn;
    public WorkflowExecutionId WorkflowExecutionId { get; } = executionId;
    public Guid ReviewId { get; } = reviewId;
    public string Source { get; } = source;
    public string ReferredBy { get; } = referredBy;
    public Guid? StageId { get; } = stageId;
    public string? ReasonCode { get; } = reasonCode;
    public string Reason { get; } = reason;
    public int WorkflowExecutionRevision { get; } = executionRevision;
}

public sealed class CommissionerReviewReleased(Guid eventId, DateTime occurredOn, WorkflowExecutionId executionId, Guid reviewId,
    Guid releasedBy, string reason, WorkflowExecutionStatus restoredStatus, int executionRevision) : IDomainEvent
{
    public Guid EventId { get; } = eventId;
    public DateTime OccurredOn { get; } = occurredOn;
    public WorkflowExecutionId WorkflowExecutionId { get; } = executionId;
    public Guid ReviewId { get; } = reviewId;
    public Guid ReleasedBy { get; } = releasedBy;
    public string Reason { get; } = reason;
    public WorkflowExecutionStatus RestoredStatus { get; } = restoredStatus;
    public int WorkflowExecutionRevision { get; } = executionRevision;
}
