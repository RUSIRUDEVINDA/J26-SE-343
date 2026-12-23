namespace StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;

/// <summary>One case's workflow execution with the case fields an institution inbox needs.</summary>
public sealed record InboxExecutionRow(Guid CaseId, string ApplicationReference, Guid SnapshotId, WorkflowExecution Execution);

/// <summary>Read-only listing of workflow executions across cases. It never changes anything.</summary>
public interface IWorkflowInboxReader
{
    Task<IReadOnlyList<InboxExecutionRow>> ListAsync(CancellationToken ct);
}
