namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Entities;

public sealed class EvaluationRunEntityConfiguration : IEntityTypeConfiguration<EvaluationRunEntity>
{
    public void Configure(EntityTypeBuilder<EvaluationRunEntity> b)
    {
        b.ToTable("evaluation_runs", WorkflowGovernanceDbContext.SchemaName);
        b.HasKey(x => x.Id); b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.LeaseCaseId).HasColumnName("lease_case_id");
        b.Property(x => x.GovernedDocumentId).HasColumnName("governed_document_id");
        b.Property(x => x.DocumentVersionId).HasColumnName("document_version_id");
        b.Property(x => x.DocumentAnalysisId).HasColumnName("document_analysis_id");
        b.Property(x => x.AnalysisRunId).HasColumnName("analysis_run_id");
        b.Property(x => x.SemanticProvider).HasColumnName("semantic_provider").HasMaxLength(100);
        b.Property(x => x.SemanticModel).HasColumnName("semantic_model").HasMaxLength(200);
        b.Property(x => x.OcrEngine).HasColumnName("ocr_engine").HasMaxLength(100);
        b.Property(x => x.ReferenceDatasetId).HasColumnName("reference_dataset_id").HasMaxLength(200);
        b.Property(x => x.ReferenceDatasetVersion).HasColumnName("reference_dataset_version").HasMaxLength(100);
        b.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        b.Property(x => x.CreatedBy).HasColumnName("created_by");
        b.Property(x => x.Status).HasColumnName("status").HasMaxLength(50);
        b.Property(x => x.EvaluatedPages).HasColumnName("evaluated_pages");
        b.Property(x => x.MetricsJson).HasColumnName("metrics_json").HasColumnType("jsonb");
        b.Property(x => x.FieldsJson).HasColumnName("fields_json").HasColumnType("jsonb");
        b.HasIndex(x => x.LeaseCaseId).HasDatabaseName("ix_evaluation_runs_case_created");
        b.HasIndex(x => x.AnalysisRunId).HasDatabaseName("ix_evaluation_runs_analysis_run");
    }
}
