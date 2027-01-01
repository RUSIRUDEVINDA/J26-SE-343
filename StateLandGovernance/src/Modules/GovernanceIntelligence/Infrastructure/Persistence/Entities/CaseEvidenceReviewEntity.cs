namespace StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence.Entities;

public sealed class CaseEvidenceReviewEntity
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid ParcelId { get; set; }
    public int Revision { get; set; }
    public Guid ReviewerActorId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public string PayloadJson { get; set; } = "";
    public string PayloadSha256 { get; set; } = "";
}
