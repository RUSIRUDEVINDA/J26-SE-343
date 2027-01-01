namespace StateLandGovernance.WorkflowGovernance.Application.DTOs;

using System.Text.Json;

/// <summary>The officer-confirmed case-to-parcel link, when one exists. Only this counts as an authoritative association.</summary>
public sealed record ConfirmedParcelLink(Guid LinkId, Guid ParcelId, Guid ConfirmedByActorId, DateTime ConfirmedAtUtc);
/// <summary>The assigned officer's declaration that C1 holds no parcel for this proposal (development assumption, pending owner confirmation).
/// Only a declaration made for the current verified facts reaches screening; a stale one is reported as missing input instead.</summary>
public sealed record NotCoveredByC1Declaration(Guid LinkId, Guid SnapshotId, Guid DeclaredByActorId, DateTime DeclaredAtUtc, string Reason);
public sealed record CaseScreeningSource(Guid CaseId, string ApplicationReference,
    VerifiedFactSnapshotDto? Snapshot, IReadOnlyList<GovernedDocumentDto> Documents, Guid? ParcelId,
    string CompletenessBinding = "", IReadOnlyList<CandidateFactDto>? FactEvidence = null, ConfirmedParcelLink? ConfirmedLink = null,
    [property: System.Text.Json.Serialization.JsonIgnore] Guid? ActiveExecutionId = null,
    [property: System.Text.Json.Serialization.JsonIgnore] IReadOnlyList<ExtentAcknowledgementDto>? ExtentAcknowledgements = null,
    // Omitted when null so that every fingerprint and stored assessment made before this state existed stays current.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NotCoveredByC1Declaration? NotCovered = null);
/// <summary>An officer's acknowledgement of a proposal-versus-parcel extent difference. The digest binds it to one snapshot, one parcel and both extents.</summary>
public sealed record ExtentAcknowledgementDto(string Digest, Guid ActorId, DateTime AtUtc, string Reason);
public sealed record AcknowledgeExtentRequest(Guid VerifiedFactSnapshotId, string Reason, Guid? ParcelId = null);
public sealed record PreparedCaseScreening(string InputFingerprint, string PolicyFingerprint,
    string? InputJson, IReadOnlyList<string> MissingInputs, string? BindingJson = null,
    bool IsDevelopmentSpatialMock = false, string? SpatialProvenanceLabel = null,
    IReadOnlyList<string>? Notes = null, string? ExtentDigest = null, bool ExtentAcknowledgementRequired = false);
public sealed record StoredCaseScreening(string Schema, Guid CaseId, Guid SnapshotId, Guid? ParcelId,
    string InputFingerprint, string PolicyFingerprint, JsonElement Assessment,
    string? InputJson = null, string? SourceBindingsJson = null, Guid? RequestedByOfficerId = null);
public sealed record CaseScreeningState(Guid CaseId, int CaseRevision, Guid? VerifiedFactSnapshotId,
    Guid? ParcelId, string Status, bool IsCurrent, IReadOnlyList<string> MissingInputs, StoredCaseScreening? LatestAssessment,
    bool IsDevelopmentSpatialMock = false, string? SpatialProvenanceLabel = null, bool ParcelConfirmed = false,
    IReadOnlyList<string>? Notes = null, bool ExtentAcknowledgementRequired = false,
    StateLandGovernance.WorkflowGovernance.Application.Screening.ScreeningDecision? Decision = null,
    string? ApplicabilityProfile = null, string? ApplicabilityLabel = null);
public sealed record StartCaseScreeningRequest(Guid VerifiedFactSnapshotId, int ExpectedCaseRevision, Guid? ParcelId = null);
public sealed record ScreeningEvidenceContext(string? Version, string? GovernanceJson,
    string? SpatialReviewJson, IReadOnlyList<string> MissingInputs, Guid? BoundCaseId = null, Guid? BoundParcelId = null);
