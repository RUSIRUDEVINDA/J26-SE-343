namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities;

public sealed class LeaseFileClearanceEntity
{
    public Guid Id { get; set; }

    public string LeaseFileId { get; set; } = "";

    public LeaseFileEntity? LeaseFile { get; set; }

    public string Panel { get; set; } = "";

    public string ExternalId { get; set; } = "";

    public string Reference { get; set; } = "";

    public string Summary { get; set; } = "";

    public int SortOrder { get; set; }
}