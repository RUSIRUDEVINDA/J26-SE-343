namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Entities;

public sealed class CaseParcelLinkConfiguration : IEntityTypeConfiguration<CaseParcelLinkEntity>
{
    public const string ActiveLinkIndexName = "ux_case_parcel_links_one_active_per_case";
    public const string RowVersionIndexName = "ux_case_parcel_links_case_row_version";

    public void Configure(EntityTypeBuilder<CaseParcelLinkEntity> b)
    {
        b.ToTable("case_parcel_links"); b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id");
        b.Property(x => x.CaseId).HasColumnName("case_id").IsRequired();
        b.Property(x => x.ParcelId).HasColumnName("parcel_id").IsRequired();
        b.Property(x => x.ConfirmedByActorId).HasColumnName("confirmed_by_actor_id").IsRequired();
        b.Property(x => x.ConfirmedAtUtc).HasColumnName("confirmed_at_utc").IsRequired();
        b.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(2000).IsRequired();
        b.Property(x => x.Source).HasColumnName("source").HasMaxLength(40).IsRequired();
        b.Property(x => x.SupersedesLinkId).HasColumnName("supersedes_link_id");
        b.Property(x => x.RevokedAtUtc).HasColumnName("revoked_at_utc");
        b.Property(x => x.RevokedBy).HasColumnName("revoked_by");
        b.Property(x => x.RowVersion).HasColumnName("row_version").IsRequired();
        b.HasOne<LeaseCaseEntity>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.CaseId).IsUnique().HasFilter("revoked_at_utc IS NULL").HasDatabaseName(ActiveLinkIndexName);
        // Two writers who read the same history cannot both insert the next row.
        b.HasIndex(x => new { x.CaseId, x.RowVersion }).IsUnique().HasDatabaseName(RowVersionIndexName);
    }
}

public sealed class CaseParcelLinkEventConfiguration : IEntityTypeConfiguration<CaseParcelLinkEventEntity>
{
    public void Configure(EntityTypeBuilder<CaseParcelLinkEventEntity> b)
    {
        b.ToTable("case_parcel_link_events"); b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id");
        b.Property(x => x.CaseId).HasColumnName("case_id").IsRequired();
        b.Property(x => x.LinkId).HasColumnName("link_id").IsRequired();
        b.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(40).IsRequired();
        b.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired();
        b.Property(x => x.PreviousParcelId).HasColumnName("previous_parcel_id");
        b.Property(x => x.ParcelId).HasColumnName("parcel_id");
        b.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(2000).IsRequired();
        b.Property(x => x.OccurredAtUtc).HasColumnName("occurred_at_utc").IsRequired();
        b.HasOne<LeaseCaseEntity>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CaseId, x.OccurredAtUtc });
    }
}
