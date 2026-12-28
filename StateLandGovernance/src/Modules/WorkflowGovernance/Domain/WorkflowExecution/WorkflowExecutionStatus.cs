namespace StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;

public enum WorkflowExecutionStatus
{
    Active,
    AwaitingConsensus,
    ReadyForFinalDecision,
    Completed,
    /// <summary>Stopped for the Land Commissioner to review (a blocking rejection or a C4 referral). No stage can start or be decided until released.</summary>
    CommissionerReview
}
