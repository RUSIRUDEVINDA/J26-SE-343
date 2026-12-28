namespace StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>PUT body. <c>ExpectedRevision</c> is the revision returned by the last GET (0 when there is no link yet).
/// <c>AcknowledgeStaleScreening</c> must be true to change the parcel after screening has an assessment for another parcel.</summary>
public sealed record ConfirmCaseParcelLinkRequest(Guid ParcelId, string Reason, int ExpectedRevision, bool AcknowledgeStaleScreening = false);

/// <summary>DELETE body (query values are also accepted by the controller).</summary>
public sealed record RevokeCaseParcelLinkRequest(string Reason, int ExpectedRevision);

public sealed record CaseParcelLinkDto(Guid LinkId, Guid ParcelId, Guid ConfirmedByActorId, DateTime ConfirmedAtUtc, string Reason, string Source);

/// <summary>Body of POST .../parcel-link/not-covered. Development assumption, pending owner confirmation.</summary>
public sealed record DeclareNotCoveredByC1Request(string Reason, int ExpectedRevision);

/// <summary>The active "C1 has no parcel for this proposal" declaration. <c>Stale</c> is true when the verified facts changed after it was made.</summary>
public sealed record CaseNotCoveredDto(Guid LinkId, Guid DeclaredByActorId, DateTime DeclaredAtUtc, string Reason, Guid BoundSnapshotId, bool Stale);

public static class ParcelLinkStates
{
    public const string None = "None";
    public const string ParcelConfirmed = "ParcelConfirmed";
    public const string NotCoveredByC1 = "NotCoveredByC1";
    public const string NotCoveredStale = "NotCoveredStale";
}

/// <summary><c>Active</c> is only ever a confirmed C1 parcel. <c>State</c> is one of <see cref="ParcelLinkStates"/>.</summary>
public sealed record CaseParcelLinkStateDto(Guid CaseId, int Revision, CaseParcelLinkDto? Active, IReadOnlyList<CaseParcelLinkEventDto> History,
    string State = ParcelLinkStates.None, CaseNotCoveredDto? NotCovered = null);

public sealed record CaseParcelLinkEventDto(string EventType, Guid ActorId, Guid? PreviousParcelId, Guid? ParcelId, string Reason, DateTime OccurredAtUtc);
