namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities;

public sealed class LeaseFileChecklistAttachmentEntity
{
    public Guid Id { get; set; }

    public string LeaseFileId { get; set; } = "";

    public string ChecklistItemId { get; set; } = "";

    public string FileName { get; set; } = "";

    public string ContentType { get; set; } = "";

    public int SizeBytes { get; set; }

    public byte[] Content { get; set; } = Array.Empty<byte>();

    public string UploadedByActorId { get; set; } = "";

    public DateTimeOffset UploadedUtc { get; set; }

    public LeaseFileEntity? LeaseFile { get; set; }
}