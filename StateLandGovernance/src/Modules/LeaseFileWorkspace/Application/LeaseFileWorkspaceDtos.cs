namespace StateLandGovernance.LeaseFileWorkspace.Application;

public sealed record LeaseFileWorkspaceCapabilitiesDto(bool Enabled, string Persistence);

public sealed record LeaseFileSearchQueryDto(
    string? Id,
    string? Name,
    string? LeadFile,
    string? District,
    string? Ds);

public sealed record LeaseFileSummaryDto(
    string Id,
    string Name,
    string LeadFileNo,
    string District,
    string DivisionalSecretariat,
    string Purpose,
    string ProcedureStage);

public sealed record LeaseFileClearanceRowDto(
    string Id,
    string Reference,
    string Summary);

public sealed record LeaseFileClearanceSnapshotsDto(
    IReadOnlyList<LeaseFileClearanceRowDto> DivisionalSecretariat,
    IReadOnlyList<LeaseFileClearanceRowDto> ProvincialLandCommissioner,
    IReadOnlyList<LeaseFileClearanceRowDto> LandCommissionerGeneral,
    IReadOnlyList<LeaseFileClearanceRowDto> OtherAgencies);

public sealed record LeaseFileDetailDto(
    string Id,
    string Name,
    string LeadFileNo,
    string District,
    string DivisionalSecretariat,
    string GnDivision,
    string IdNo,
    string DsFileNo,
    string DsFileYear,
    string ProvFileNo,
    string ProvFileYear,
    string LeadFileNoDetail,
    string LeadFileYear,
    string Purpose,
    string ProcedureStage,
    bool RequiresMinisterApproval,
    bool? KachcharyQualified,
    LeaseFileClearanceSnapshotsDto ClearanceSnapshots,
    IReadOnlyList<string> IntakeCheckedIds);

public sealed record LeaseFileWorkflowDto(
    string LeaseFileId,
    string ActorId,
    IReadOnlyDictionary<string, bool> AccessChecked,
    IReadOnlyDictionary<string, bool> IncludeChecked,
    string DsRecommendation,
    bool IntakeStepDone,
    bool ClearanceStepDone,
    string? PurposeOverride,
    DateTimeOffset UpdatedUtc);

public sealed record UpdateLeaseFileWorkflowDto(
    IReadOnlyDictionary<string, bool>? AccessChecked,
    IReadOnlyDictionary<string, bool>? IncludeChecked,
    string? DsRecommendation,
    bool? IntakeStepDone,
    bool? ClearanceStepDone,
    string? PurposeOverride);