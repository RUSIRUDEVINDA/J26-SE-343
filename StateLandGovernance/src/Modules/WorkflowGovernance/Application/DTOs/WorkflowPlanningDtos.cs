namespace StateLandGovernance.WorkflowGovernance.Application.DTOs;

public sealed record RoutingPolicyDto(string Identifier, string Version, string SourceReference,
    Guid ApprovedByActorId, DateTime EffectiveFrom, DateTime? EffectiveUntil,
    IReadOnlyDictionary<string, string> ApplicableFacts, IReadOnlyList<string> Institutions,
    bool RequiresCommissionerApproval, int StandardDays, int DivisionalDays, int CommissionerDays,
    string StandardCapability, string DivisionalCapability, string CommissionerCapability,
    IReadOnlyList<string> RequiredEvidence, ProjectRoutingContext? ProjectRouting = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? FactValueAliases = null);
public sealed record ProjectRoutingContext(string SourceReference, string Version, string SpatialVersion,
    bool IsDevelopmentMock, IReadOnlyList<string> Provinces,
    IReadOnlyDictionary<string, string> SelectedDepartmentReasons, decimal CabinetThresholdAcres = 50m,
    DistrictLandUseRoutingDataset? DistrictLandUseDataset = null, RoutingRuleSet? RuleSet = null);
/// <summary>
/// One condition on one input. Every operator that is set must hold. An empty condition only asks that the input exists.
/// <c>AnyOf</c> compares whole values, <c>Contains</c> looks for a word inside free text, <c>Is</c> is for officer-ticked flags,
/// and the four number operators are for <c>extent_acres</c>.
/// </summary>
public sealed record RoutingCondition(IReadOnlyList<string>? AnyOf = null, IReadOnlyList<string>? Contains = null,
    decimal? Gt = null, decimal? Gte = null, decimal? Lt = null, decimal? Lte = null, bool? Is = null);
/// <summary>
/// A reviewed routing rule. <c>When</c> conditions are all required; an empty <c>When</c> means every case. A rule that is not
/// <c>Active</c> is kept in the file with its reason and is never applied. Rules only ever add; <c>Replaces</c> names a base stage
/// that another institution takes over (inter-provincial office instead of the provincial land commissioner).
/// </summary>
public sealed record RoutingRule(string Id, IReadOnlyDictionary<string, RoutingCondition> When, IReadOnlyList<string> Add,
    string Note, bool Active = true, string? InactiveReason = null, IReadOnlyList<string>? Replaces = null,
    IReadOnlyList<string>? AddEvidence = null, string Mode = "auto");
public sealed record RoutingDsDivision(string Name, IReadOnlyList<string> Aliases, string District, IReadOnlyList<string>? GnDivisions = null);
public sealed record RoutingGeography(IReadOnlyDictionary<string, string> DistrictProvince,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? DistrictAliases = null, IReadOnlyList<RoutingDsDivision>? DsDivisions = null,
    GeographySource? Source = null);
/// <summary>Where the geography reference data came from and which version a plan was checked against.</summary>
public sealed record GeographySource(string Identifier, string Version, string Origin, string PackageLicence, string DataLicenceNote,
    string RetrievedOn, string ArtefactSha256, bool IsDevelopmentMock);
public sealed record RoutingInstitutionDefinition(string Code, string Name, string? Reason = null);
public sealed record RoutingRuleSet(string Identifier, string Version, string SourceReference, DateTime EffectiveFrom,
    IReadOnlyList<RoutingInstitutionDefinition> NewInstitutions,
    IReadOnlyDictionary<string, IReadOnlyList<string>> LandUseCategories,
    IReadOnlyDictionary<string, IReadOnlyList<string>> ApplicantCategories,
    RoutingGeography? Geography, IReadOnlyList<RoutingRule> Rules);
public sealed record DistrictLandUseRoutingDataset(string SourceReference, string Version,
    IReadOnlyList<DistrictLandUseRoutingRule> Districts,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? LandUseInstitutionReasons = null,
    IReadOnlyList<LocalAreaLandUseRoutingRule>? LocalAreas = null);
public sealed record DistrictLandUseRoutingRule(string District, IReadOnlyList<string> DistrictAliases,
    string Province, IReadOnlyDictionary<string, IReadOnlyList<string>> LandUseAliases,
    IReadOnlyDictionary<string, string> ExternalInstitutionReasons);
public sealed record LocalAreaLandUseRoutingRule(string LocalArea, IReadOnlyList<string> LocalAreaAliases,
    string DsAreaName, IReadOnlyList<string> DsAreaAliases, string Province,
    IReadOnlyDictionary<string, IReadOnlyList<string>> LandUseAliases,
    IReadOnlyDictionary<string, string> ExternalInstitutionReasons,
    bool IsDsFallback = false);
public sealed record PlanStageDto(Guid Id, string Code, string Institution, string Capability,
    string Type, IReadOnlyList<Guid> Dependencies, int? TargetDays, string Explanation);
public sealed record WorkflowPlanDto(Guid Id, int Revision, string Status, Guid SnapshotId,
    string RuleIdentifier, string RuleVersion, string Binding, Guid GeneratedBy, Guid? ApprovedBy,
    DateTime CreatedAt, DateTime? ApprovedAt, string? RevisionReason,
    IReadOnlyList<string> RequiredEvidence, IReadOnlyList<PlanStageDto> Stages,
    string InputBindingsJson = "", Guid? SupersededBy = null, DateTime? SupersededAt = null);
public sealed record WorkflowPlanningState(Guid CaseId, int CaseRevision, Guid? SnapshotId,
    bool Ready, IReadOnlyList<string> MissingInputs, string? Binding,
    WorkflowPlanDto? ActivePlan, IReadOnlyList<WorkflowPlanDto> History, bool CanApprove,
    IReadOnlyList<PlanSuggestion>? Suggestions = null,
    IReadOnlyList<string>? AddableInstitutions = null, PlanAdditionAvailability? Addition = null);
/// <summary>Whether the DS can add an institution to the plan right now, and a plain sentence saying why or why not.</summary>
public sealed record PlanAdditionAvailability(bool Allowed, string Message);
/// <summary>A DS addition recorded on the plan: who, when, why, and the rule ids when it came from a suggestion.</summary>
public sealed record PlanAddition(string Institution, string Reason, IReadOnlyList<string> RuleIds, Guid ActorId, DateTime At);
public sealed record AddPlanInstitutionRequest(Guid VerifiedFactSnapshotId, int ExpectedCaseRevision, Guid ExpectedPlanId,
    int ExpectedPlanRevision, string Institution, string Reason, IReadOnlyList<string>? RuleIds = null);
/// <summary>An institution a rule suggests but does not add. The DS decides; nothing here is stored in the plan or its fingerprint.</summary>
public sealed record PlanSuggestion(string Institution, IReadOnlyList<string> RuleIds, string Reason);
public sealed record GenerateWorkflowPlanRequest(Guid VerifiedFactSnapshotId, int ExpectedCaseRevision,
    Guid? ExpectedPlanId, int? ExpectedPlanRevision, string? RevisionReason);
public sealed record ApproveWorkflowPlanRequest(Guid VerifiedFactSnapshotId, int ExpectedCaseRevision,
    int ExpectedPlanRevision);
