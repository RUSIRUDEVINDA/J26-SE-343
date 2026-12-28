namespace StateLandGovernance.WorkflowGovernance.Application.Interfaces;

using StateLandGovernance.WorkflowGovernance.Domain.ParcelLinks;

/// <summary>Read side used by screening: the officer-confirmed parcel for a case, or none.</summary>
public interface ICaseParcelLinkReader
{
    Task<CaseParcelLink?> GetActiveAsync(Guid caseId, CancellationToken ct = default);
}

public interface ICaseParcelLinkStore : ICaseParcelLinkReader
{
    Task<CaseParcelLinkHistory> GetHistoryAsync(Guid caseId, CancellationToken ct = default);
    /// <summary>Writes the new link, the revoked link and the audit event in one transaction. Throws
    /// <see cref="ParcelLinkConflictException"/> when another change got in first.</summary>
    Task SaveAsync(ParcelLinkChange change, CancellationToken ct = default);
    Task<IReadOnlyList<ParcelLinkAuditEvent>> ListEventsAsync(Guid caseId, CancellationToken ct = default);
}

public enum ParcelLookupResult { Found, NotFound, Unavailable }

/// <summary>C3-owned port for asking C1 whether a parcel exists. C3 never reads C1 tables.</summary>
public interface IParcelDirectory
{
    Task<ParcelLookupResult> LookupAsync(Guid parcelId, CancellationToken ct = default);
}
