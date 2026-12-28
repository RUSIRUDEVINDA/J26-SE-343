namespace StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>PUT body. <c>ExpectedRevision</c> is the revision returned by the last GET (0 when there is no link yet).
/// <c>AcknowledgeStaleScreening</c> must be true to change the parcel after screening has an assessment for another parcel.</summary>
public sealed record ConfirmCaseParcelLinkRequest(Guid ParcelId, string Reason, int ExpectedRevision, bool AcknowledgeStaleScreening = false);

/// <summary>DELETE body (query values are also accepted by the controller).</summary>
public sealed record RevokeCaseParcelLinkRequest(string Reason, int ExpectedRevision);

public sealed record CaseParcelLinkDto(Guid LinkId, Guid ParcelId, Guid ConfirmedByActorId, DateTime ConfirmedAtUtc, string Reason, string Source);

public sealed record CaseParcelLinkStateDto(Guid CaseId, int Revision, CaseParcelLinkDto? Active, IReadOnlyList<CaseParcelLinkEventDto> History);

public sealed record CaseParcelLinkEventDto(string EventType, Guid ActorId, Guid? PreviousParcelId, Guid? ParcelId, string Reason, DateTime OccurredAtUtc);
