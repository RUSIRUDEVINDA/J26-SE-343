using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence.Entities;

namespace StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence.Configurations;

public sealed class CaseEvidenceReviewConfiguration : IEntityTypeConfiguration<CaseEvidenceReviewEntity>
{
    public void Configure(EntityTypeBuilder<CaseEvidenceReviewEntity> builder)
    {
        builder.ToTable("case_evidence_reviews", t => t.HasCheckConstraint("ck_case_evidence_review_revision", "\"Revision\" > 0"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.PayloadSha256).HasMaxLength(64).IsRequired();
        // One row per revision: a concurrent second save of the same revision is rejected.
        builder.HasIndex(x => new { x.CaseId, x.ParcelId, x.Revision }).IsUnique();
    }
}
