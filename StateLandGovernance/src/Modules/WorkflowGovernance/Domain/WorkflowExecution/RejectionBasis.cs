namespace StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;

/// <summary>Why an institution rejected. Recorded with every new rejection (D7). Older stored rejections have none.</summary>
public enum RejectionBasis
{
    /// <summary>The rejection rests on a rule or law that cannot be waived.</summary>
    Strict,
    /// <summary>The rejection is a recommendation the Commissioner may weigh.</summary>
    Advisory
}
