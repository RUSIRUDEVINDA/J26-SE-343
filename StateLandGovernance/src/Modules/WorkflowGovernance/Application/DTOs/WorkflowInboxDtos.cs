namespace StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>One stage that belongs to the caller's institution. Waiting or decided; never another institution's stage.</summary>
public sealed record InstitutionInboxItemDto(
    Guid CaseId, string CaseReference, string? LandUse, string? Extent, string? District,
    Guid StageId, string StageCode, string StageName, string Institution,
    string Status, string? Outcome, DateTime WaitingSinceUtc, double WaitingHours, DateTime? DecidedAtUtc,
    IReadOnlyList<string> RuleIds,
    string? LeasePeriod = null, string? Purpose = null, DateTime? DueDateUtc = null, string DueDateBasis = Commands.WorkflowInboxService.DueDateNotSet);
