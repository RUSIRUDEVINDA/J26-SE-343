using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

#nullable disable

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LeaseFileWorkspaceDbContext))]
partial class LeaseFileWorkspaceDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasDefaultSchema("lease_file_workspace")
            .HasAnnotation("ProductVersion", "8.0.2")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        modelBuilder.Entity("StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities.LeaseFileClearanceEntity", b =>
        {
            b.Property<Guid>("Id").HasColumnType("uuid");
            b.Property<string>("ExternalId").HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("LeaseFileId").IsRequired().HasColumnType("character varying(32)");
            b.Property<string>("Panel").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)");
            b.Property<string>("Reference").IsRequired().HasColumnType("text");
            b.Property<int>("SortOrder").HasColumnType("integer");
            b.Property<string>("Summary").IsRequired().HasColumnType("text");
            b.HasKey("Id");
            b.HasIndex("LeaseFileId", "Panel", "SortOrder");
            b.ToTable("lease_file_clearances", "lease_file_workspace");
        });

        modelBuilder.Entity("StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities.LeaseFileEntity", b =>
        {
            b.Property<string>("Id").HasMaxLength(32).HasColumnType("character varying(32)");
            b.Property<string>("DefaultIntakeCheckedIdsJson").IsRequired().HasColumnType("jsonb");
            b.Property<string>("District").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("DivisionalSecretariat").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("DsFileNo").IsRequired().HasColumnType("text");
            b.Property<string>("DsFileYear").IsRequired().HasColumnType("text");
            b.Property<string>("GnDivision").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("IdNo").IsRequired().HasColumnType("text");
            b.Property<bool?>("KachcharyQualified").HasColumnType("boolean");
            b.Property<string>("LeadFileNo").IsRequired().HasColumnType("text");
            b.Property<string>("LeadFileNoDetail").IsRequired().HasColumnType("text");
            b.Property<string>("LeadFileYear").IsRequired().HasColumnType("text");
            b.Property<string>("Name").IsRequired().HasMaxLength(256).HasColumnType("character varying(256)");
            b.Property<string>("ProcedureStage").IsRequired().HasColumnType("text");
            b.Property<string>("ProvFileNo").IsRequired().HasColumnType("text");
            b.Property<string>("ProvFileYear").IsRequired().HasColumnType("text");
            b.Property<string>("Purpose").IsRequired().HasColumnType("text");
            b.Property<bool>("RequiresMinisterApproval").HasColumnType("boolean");
            b.HasKey("Id");
            b.ToTable("lease_files", "lease_file_workspace");
        });

        modelBuilder.Entity("StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities.LeaseFileWorkflowSessionEntity", b =>
        {
            b.Property<string>("LeaseFileId").HasMaxLength(32).HasColumnType("character varying(32)");
            b.Property<string>("ActorId").HasMaxLength(128).HasColumnType("character varying(128)");
            b.Property<string>("AccessCheckedJson").IsRequired().HasColumnType("jsonb");
            b.Property<bool>("ClearanceStepDone").HasColumnType("boolean");
            b.Property<string>("DsRecommendation").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)");
            b.Property<string>("IncludeCheckedJson").IsRequired().HasColumnType("jsonb");
            b.Property<bool>("IntakeStepDone").HasColumnType("boolean");
            b.Property<string>("PurposeOverride").HasMaxLength(32).HasColumnType("character varying(32)");
            b.Property<DateTimeOffset>("UpdatedUtc").HasColumnType("timestamp with time zone");
            b.HasKey("LeaseFileId", "ActorId");
            b.ToTable("lease_file_workflow_sessions", "lease_file_workspace");
        });

        modelBuilder.Entity("StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities.LeaseFileClearanceEntity", b =>
        {
            b.HasOne("StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities.LeaseFileEntity", "LeaseFile")
                .WithMany("Clearances")
                .HasForeignKey("LeaseFileId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
            b.Navigation("LeaseFile");
        });

        modelBuilder.Entity("StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities.LeaseFileChecklistAttachmentEntity", b =>
        {
            b.Property<Guid>("Id").HasColumnType("uuid");
            b.Property<string>("ChecklistItemId").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<byte[]>("Content").IsRequired().HasColumnType("bytea");
            b.Property<string>("ContentType").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            b.Property<string>("FileName").IsRequired().HasMaxLength(256).HasColumnType("character varying(256)");
            b.Property<string>("LeaseFileId").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            b.Property<int>("SizeBytes").HasColumnType("integer");
            b.Property<string>("UploadedByActorId").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            b.Property<DateTimeOffset>("UploadedUtc").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("LeaseFileId", "ChecklistItemId");
            b.ToTable("lease_file_checklist_attachments", "lease_file_workspace");
        });

        modelBuilder.Entity("StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities.LeaseFileEntity", b =>
        {
            b.Navigation("Clearances");
        });

        modelBuilder.Entity("StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities.LeaseFileChecklistAttachmentEntity", b =>
        {
            b.HasOne("StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities.LeaseFileEntity", "LeaseFile")
                .WithMany()
                .HasForeignKey("LeaseFileId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
            b.Navigation("LeaseFile");
        });
    }
}