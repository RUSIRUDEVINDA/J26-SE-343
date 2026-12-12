namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities;

public sealed class LeaseFileWorkflowSessionEntity
{
    public string LeaseFileId { get; set; } = "";

    public string ActorId { get; set; } = "";

    public string AccessCheckedJson { get; set; } = "{}";

    public string IncludeCheckedJson { get; set; } = "{}";

    public string DsRecommendation { get; set; } = "";

    public bool IntakeStepDone { get; set; }

    public bool ClearanceStepDone { get; set; }

    public string? PurposeOverride { get; set; }

    public DateTimeOffset UpdatedUtc { get; set; }
}