namespace StateLandGovernance.WorkflowGovernance.Application.Interfaces;

using StateLandGovernance.WorkflowGovernance.Application.DTOs;

public interface IEvaluationRunStore
{
    Task<IReadOnlyList<EvaluationRunDto>> ListForCaseAsync(Guid caseId, CancellationToken ct = default);
    Task<EvaluationRunDto?> GetAsync(Guid caseId, Guid evaluationRunId, CancellationToken ct = default);
    Task<EvaluationRunDto> CreateAsync(Guid caseId, CreateEvaluationRunRequest request, Guid evaluator, CancellationToken ct = default);
}
