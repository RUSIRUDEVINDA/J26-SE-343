namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Entities;

/// <summary>
/// Entity Framework Core DbContext for Component 3 (WorkflowGovernance) persistence boundary.
/// Encapsulated strictly within the Infrastructure layer.
/// Uses dedicated PostgreSQL schema "workflow_governance".
/// </summary>
public class WorkflowGovernanceDbContext : DbContext
{
    public const string SchemaName = "workflow_governance";

    public WorkflowGovernanceDbContext(DbContextOptions<WorkflowGovernanceDbContext> options)
        : base(options)
    {
    }

    public DbSet<LeaseCaseEntity> LeaseCases => Set<LeaseCaseEntity>();
    public DbSet<CompletenessDefinitionEntity> CompletenessDefinitions => Set<CompletenessDefinitionEntity>();
    public DbSet<GovernedDocumentEntity> GovernedDocuments => Set<GovernedDocumentEntity>();
    public DbSet<DocumentVersionEntity> DocumentVersions => Set<DocumentVersionEntity>();
    public DbSet<DocumentAnalysisEntity> DocumentAnalyses => Set<DocumentAnalysisEntity>();
    public DbSet<AnalysisRunEntity> AnalysisRuns => Set<AnalysisRunEntity>();
    public DbSet<HumanFactVerificationEntity> HumanFactVerifications => Set<HumanFactVerificationEntity>();
    public DbSet<VerifiedFactSnapshotEntity> VerifiedFactSnapshots => Set<VerifiedFactSnapshotEntity>();
    public DbSet<DocumentCompletenessAssessmentEntity> DocumentCompletenessAssessments => Set<DocumentCompletenessAssessmentEntity>();
    public DbSet<WorkflowPlanEntity> WorkflowPlans => Set<WorkflowPlanEntity>();
    public DbSet<WorkflowExecutionEntity> WorkflowExecutions => Set<WorkflowExecutionEntity>();
    public DbSet<InstitutionalRoutingConfigEntity> InstitutionalRoutingConfigs => Set<InstitutionalRoutingConfigEntity>();
    public DbSet<EvaluationRunEntity> EvaluationRuns => Set<EvaluationRunEntity>();

    public DbSet<CaseAssignmentEntity> CaseAssignments => Set<CaseAssignmentEntity>();
    public DbSet<IntakeJurisdictionPolicyEntity> IntakeJurisdictionPolicies => Set<IntakeJurisdictionPolicyEntity>();
    public DbSet<CaseParcelLinkEntity> CaseParcelLinks => Set<CaseParcelLinkEntity>();
    public DbSet<CaseParcelLinkEventEntity> CaseParcelLinkEvents => Set<CaseParcelLinkEventEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(WorkflowGovernanceDbContext).Assembly);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<IntakeJurisdictionPolicyEntity>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Jurisdiction policies are append-only. Publish a new version.");
        if (ChangeTracker.Entries<CaseParcelLinkEventEntity>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Parcel link audit events are append-only.");
        if (ChangeTracker.Entries<CaseParcelLinkEntity>().Any(x => x.State == EntityState.Deleted))
            throw new InvalidOperationException("Parcel links are never deleted. Revoke the link instead.");
        if (ChangeTracker.Entries<InstitutionalRoutingConfigEntity>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Routing definitions are append-only. Publish a new version.");
        if (ChangeTracker.Entries<CompletenessDefinitionEntity>().Any(x =>
            x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Completeness definitions are append-only. Publish a new version.");
        if (ChangeTracker.Entries<EvaluationRunEntity>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Evaluation runs are immutable. Create a new evaluation run.");
        return base.SaveChangesAsync(cancellationToken);
    }
}
