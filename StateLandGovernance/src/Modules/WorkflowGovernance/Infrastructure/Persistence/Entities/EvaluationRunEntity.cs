namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Entities;

public sealed class EvaluationRunEntity
{
    public Guid Id { get; set; }
    public Guid LeaseCaseId { get; set; }
    public Guid GovernedDocumentId { get; set; }
    public Guid DocumentVersionId { get; set; }
    public Guid DocumentAnalysisId { get; set; }
    public Guid AnalysisRunId { get; set; }
    public string SemanticProvider { get; set; } = string.Empty;
    public string SemanticModel { get; set; } = string.Empty;
    public string OcrEngine { get; set; } = string.Empty;
    public string ReferenceDatasetId { get; set; } = string.Empty;
    public string ReferenceDatasetVersion { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public string Status { get; set; } = string.Empty;
    public int EvaluatedPages { get; set; }
    public string MetricsJson { get; set; } = "{}";
    public string FieldsJson { get; set; } = "[]";
}
