using Microsoft.EntityFrameworkCore;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities;

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

public sealed class LeaseFileWorkspaceDbContext : DbContext
{
    public const string SchemaName = "lease_file_workspace";

    public LeaseFileWorkspaceDbContext(DbContextOptions<LeaseFileWorkspaceDbContext> options)
        : base(options)
    {
    }

    public DbSet<LeaseFileEntity> LeaseFiles => Set<LeaseFileEntity>();

    public DbSet<LeaseFileClearanceEntity> LeaseFileClearances =>
        Set<LeaseFileClearanceEntity>();

    public DbSet<LeaseFileWorkflowSessionEntity> WorkflowSessions =>
        Set<LeaseFileWorkflowSessionEntity>();

    public DbSet<LeaseFileChecklistAttachmentEntity> ChecklistAttachments =>
        Set<LeaseFileChecklistAttachmentEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<LeaseFileEntity>(entity =>
        {
            entity.ToTable("lease_files");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasMaxLength(32);
            entity.Property(e => e.Name).HasMaxLength(256);
            entity.Property(e => e.LeadFileNo).HasMaxLength(64);
            entity.Property(e => e.District).HasMaxLength(64);
            entity.Property(e => e.DivisionalSecretariat).HasMaxLength(64);
            entity.Property(e => e.GnDivision).HasMaxLength(64);
            entity.Property(e => e.DefaultIntakeCheckedIdsJson).HasColumnType("jsonb");
        });

        modelBuilder.Entity<LeaseFileClearanceEntity>(entity =>
        {
            entity.ToTable("lease_file_clearances");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Panel).HasMaxLength(16);
            entity.Property(e => e.ExternalId).HasMaxLength(64);
            entity.HasOne(e => e.LeaseFile)
                .WithMany(f => f.Clearances)
                .HasForeignKey(e => e.LeaseFileId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.LeaseFileId, e.Panel, e.SortOrder });
        });

        modelBuilder.Entity<LeaseFileWorkflowSessionEntity>(entity =>
        {
            entity.ToTable("lease_file_workflow_sessions");
            entity.HasKey(e => new { e.LeaseFileId, e.ActorId });
            entity.Property(e => e.LeaseFileId).HasMaxLength(32);
            entity.Property(e => e.ActorId).HasMaxLength(128);
            entity.Property(e => e.AccessCheckedJson).HasColumnType("jsonb");
            entity.Property(e => e.IncludeCheckedJson).HasColumnType("jsonb");
            entity.Property(e => e.DsRecommendation).HasMaxLength(16);
            entity.Property(e => e.PurposeOverride).HasMaxLength(32);
        });

        modelBuilder.Entity<LeaseFileChecklistAttachmentEntity>(entity =>
        {
            entity.ToTable("lease_file_checklist_attachments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.LeaseFileId).HasMaxLength(32);
            entity.Property(e => e.ChecklistItemId).HasMaxLength(64);
            entity.Property(e => e.FileName).HasMaxLength(256);
            entity.Property(e => e.ContentType).HasMaxLength(128);
            entity.Property(e => e.UploadedByActorId).HasMaxLength(128);
            entity.Property(e => e.Content);
            entity.HasIndex(e => new { e.LeaseFileId, e.ChecklistItemId });
            entity.HasOne(e => e.LeaseFile)
                .WithMany()
                .HasForeignKey(e => e.LeaseFileId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}