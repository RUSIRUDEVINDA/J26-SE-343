namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Entities;

public sealed class CaseParcelLinkEntity
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid ParcelId { get; set; }
    public Guid ConfirmedByActorId { get; set; }
    public DateTime ConfirmedAtUtc { get; set; }
    public string Reason { get; set; } = "";
    public string Source { get; set; } = "";
    public Guid? SupersedesLinkId { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public Guid? RevokedBy { get; set; }
    public int RowVersion { get; set; }
}

/// <summary>Append-only audit record for parcel link changes. It is never updated or deleted.</summary>
public sealed class CaseParcelLinkEventEntity
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid LinkId { get; set; }
    public string EventType { get; set; } = "";
    public Guid ActorId { get; set; }
    public Guid? PreviousParcelId { get; set; }
    public Guid? ParcelId { get; set; }
    public string Reason { get; set; } = "";
    public DateTime OccurredAtUtc { get; set; }
}
