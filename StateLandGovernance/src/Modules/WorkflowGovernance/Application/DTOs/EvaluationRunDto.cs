namespace StateLandGovernance.WorkflowGovernance.Application.DTOs;

public sealed record EvaluationMetricDto(string Status, decimal? Value, int? Numerator = null, int? Denominator = null);

public sealed record EvaluationFieldResultDto(
    string FieldKey, string? ExpectedValue, string? PredictedValue,
    string? NormalizedExpected, string? NormalizedPredicted,
    bool? ExactMatch, bool? NormalizedMatch, decimal? Confidence,
    int? Page, bool? Grounded, string Status, string? Note);

public sealed record EvaluationRunDto(
    Guid Id, Guid CaseId, Guid DocumentId, Guid DocumentVersionId,
    Guid AnalysisId, Guid AnalysisRunId, string SemanticProvider,
    string SemanticModel, string OcrEngine, string ReferenceDatasetId,
    string ReferenceDatasetVersion, DateTime CreatedAt, Guid CreatedBy,
    string Status, int EvaluatedPages,
    IReadOnlyDictionary<string, EvaluationMetricDto> Metrics,
    IReadOnlyList<EvaluationFieldResultDto> Fields);

public sealed record CreateEvaluationRunRequest(
    Guid AnalysisRunId, string ReferenceDatasetId, string ReferenceDatasetVersion,
    IReadOnlyDictionary<string, string>? ExpectedFields,
    string? ReferenceText = null, string? OcrEngine = null);
