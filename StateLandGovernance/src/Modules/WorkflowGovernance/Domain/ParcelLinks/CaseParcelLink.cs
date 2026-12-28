namespace StateLandGovernance.WorkflowGovernance.Domain.ParcelLinks;

using StateLandGovernance.WorkflowGovernance.Domain.Exceptions;

/// <summary>The officer-confirmed association between one lease case and one C1 parcel.
/// A browser-selected parcel is only a proposal; only this record is an authoritative association.</summary>
public sealed class CaseParcelLink
{
    public const string OfficerConfirmed = "OfficerConfirmed";
    public const int MaxReasonLength = 2000;

    public Guid Id { get; }
    public Guid CaseId { get; }
    public Guid ParcelId { get; }
    public Guid ConfirmedByActorId { get; }
    public DateTime ConfirmedAtUtc { get; }
    public string Reason { get; }
    public string Source { get; }
    public Guid? SupersedesLinkId { get; }
    /// <summary>1-based position of this row among all links of the case. Used for optimistic concurrency.</summary>
    public int RowVersion { get; }
    public DateTime? RevokedAtUtc { get; private set; }
    public Guid? RevokedBy { get; private set; }
    public bool IsActive => RevokedAtUtc is null;

    public CaseParcelLink(Guid id, Guid caseId, Guid parcelId, Guid confirmedByActorId, DateTime confirmedAtUtc, string reason,
        string source, Guid? supersedesLinkId, int rowVersion, DateTime? revokedAtUtc = null, Guid? revokedBy = null)
    {
        Id = id; CaseId = caseId; ParcelId = parcelId; ConfirmedByActorId = confirmedByActorId; ConfirmedAtUtc = confirmedAtUtc;
        Reason = reason; Source = source; SupersedesLinkId = supersedesLinkId; RowVersion = rowVersion;
        RevokedAtUtc = revokedAtUtc; RevokedBy = revokedBy;
    }

    internal void Revoke(Guid actorId, DateTime atUtc)
    {
        if (!IsActive) throw new ParcelLinkConflictException("This parcel link was already revoked.");
        RevokedAtUtc = atUtc; RevokedBy = actorId;
    }
}

public static class ParcelLinkEventTypes
{
    public const string Confirmed = "ParcelLinkConfirmed";
    public const string Changed = "ParcelLinkChanged";
    public const string Revoked = "ParcelLinkRevoked";
}

/// <summary>One append-only audit record: who did what to which parcel link, from which previous parcel, and why.</summary>
public sealed record ParcelLinkAuditEvent(Guid Id, Guid CaseId, Guid LinkId, string EventType, Guid ActorId,
    Guid? PreviousParcelId, Guid? ParcelId, string Reason, DateTime OccurredAtUtc);

/// <summary>The outcome of one confirm or revoke: the rows to write, in one unit.</summary>
public sealed record ParcelLinkChange(CaseParcelLink? NewLink, CaseParcelLink? RevokedLink, ParcelLinkAuditEvent Event);

public sealed class ParcelLinkConflictException(string message) : WorkflowGovernanceDomainException(message);
/// <summary>A bad request value (missing reason, empty parcel id). It is an ArgumentException so the API answers 400, not 409.</summary>
public sealed class ParcelLinkValidationException(string message) : ArgumentException(message);

/// <summary>All links ever recorded for one case. Enforces: at most one active link, a reason on every change,
/// and a revision check so two officers cannot overwrite each other.</summary>
public sealed class CaseParcelLinkHistory
{
    private readonly List<CaseParcelLink> _links;
    public Guid CaseId { get; }
    public IReadOnlyList<CaseParcelLink> Links => _links;
    /// <summary>The number of rows ever recorded; it is the value a caller must send back as the expected revision.</summary>
    public int Revision => _links.Count;
    public CaseParcelLink? Active => _links.SingleOrDefault(x => x.IsActive);

    public CaseParcelLinkHistory(Guid caseId, IEnumerable<CaseParcelLink> links)
    {
        CaseId = caseId;
        _links = links.OrderBy(x => x.RowVersion).ToList();
        if (_links.Any(x => x.CaseId != caseId)) throw new ParcelLinkValidationException("A parcel link belongs to a different case.");
        if (_links.Count(x => x.IsActive) > 1) throw new ParcelLinkConflictException("More than one active parcel link exists for this case.");
    }

    private static string CleanReason(string? reason)
    {
        var text = reason?.Trim();
        if (string.IsNullOrEmpty(text)) throw new ParcelLinkValidationException("Record why this parcel belongs to the case.");
        if (text.Length > CaseParcelLink.MaxReasonLength) throw new ParcelLinkValidationException($"The reason must be {CaseParcelLink.MaxReasonLength} characters or fewer.");
        return text;
    }

    private void CheckRevision(int expectedRevision)
    {
        if (expectedRevision != Revision)
            throw new ParcelLinkConflictException($"The parcel link changed since you loaded it (expected revision {expectedRevision}, current {Revision}). Reload and try again.");
    }

    /// <summary>Confirms a parcel. If another parcel is active, that link is revoked and replaced in the same change.</summary>
    public ParcelLinkChange Confirm(Guid parcelId, Guid actorId, string? reason, int expectedRevision, DateTime nowUtc)
    {
        if (parcelId == Guid.Empty) throw new ParcelLinkValidationException("A parcel id is required.");
        if (actorId == Guid.Empty) throw new ParcelLinkValidationException("An actor is required.");
        var clean = CleanReason(reason);
        CheckRevision(expectedRevision);
        var previous = Active;
        if (previous is not null && previous.ParcelId == parcelId)
            throw new ParcelLinkConflictException("This parcel is already confirmed for the case.");
        previous?.Revoke(actorId, nowUtc);
        var link = new CaseParcelLink(Guid.NewGuid(), CaseId, parcelId, actorId, nowUtc, clean, CaseParcelLink.OfficerConfirmed,
            previous?.Id, Revision + 1);
        _links.Add(link);
        var evt = new ParcelLinkAuditEvent(Guid.NewGuid(), CaseId, link.Id,
            previous is null ? ParcelLinkEventTypes.Confirmed : ParcelLinkEventTypes.Changed, actorId, previous?.ParcelId, parcelId, clean, nowUtc);
        return new(link, previous, evt);
    }

    public ParcelLinkChange Revoke(Guid actorId, string? reason, int expectedRevision, DateTime nowUtc)
    {
        if (actorId == Guid.Empty) throw new ParcelLinkValidationException("An actor is required.");
        var clean = CleanReason(reason);
        CheckRevision(expectedRevision);
        var active = Active ?? throw new ParcelLinkConflictException("There is no active parcel link to revoke.");
        active.Revoke(actorId, nowUtc);
        var evt = new ParcelLinkAuditEvent(Guid.NewGuid(), CaseId, active.Id, ParcelLinkEventTypes.Revoked, actorId,
            active.ParcelId, null, clean, nowUtc);
        return new(null, active, evt);
    }
}
