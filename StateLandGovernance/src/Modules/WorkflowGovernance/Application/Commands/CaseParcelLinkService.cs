namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Exceptions;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.LeaseCases;
using StateLandGovernance.WorkflowGovernance.Domain.ParcelLinks;

/// <summary>Records, changes and revokes the officer-confirmed link between a case and a C1 parcel.
/// Only the officer who holds the case's active reviewer assignment may change it. Every change is
/// written with an append-only audit event (who, previous parcel, reason).</summary>
public sealed class CaseParcelLinkService(ICaseParcelLinkStore store, ICaseAssignmentStore assignments, IParcelDirectory parcels,
    ILeaseCaseRepository cases, TimeProvider clock, ICaseScreeningReadiness? screening = null)
{
    public const string ReviewerCapability = "CaseWorkspaceReviewer";

    private async Task RequireCaseAsync(Guid caseId, CancellationToken ct) =>
        _ = await cases.GetByIdAsync(new(caseId), ct) ?? throw new LeaseCaseNotFoundException(caseId);

    /// <summary>The caller must hold the case's current reviewer assignment with the reviewer capability.</summary>
    public async Task RequireAssignedOfficerAsync(Guid caseId, Guid actorId, CancellationToken ct)
    {
        var state = await assignments.ReadAsync(caseId, ct);
        var grant = state?.Active;
        if (grant is null || grant.ActorId != actorId || !CaseAssignmentService.IsActive(grant, clock.GetUtcNow())
            || !grant.Capabilities.Contains(ReviewerCapability, StringComparer.Ordinal))
            throw new UnauthorizedAccessException("Only the officer assigned to this case can confirm its parcel.");
    }

    public async Task<CaseParcelLinkStateDto> GetAsync(Guid caseId, CancellationToken ct)
    {
        await RequireCaseAsync(caseId, ct);
        var history = await store.GetHistoryAsync(caseId, ct);
        var events = await store.ListEventsAsync(caseId, ct);
        var c = await cases.GetByIdAsync(new(caseId), ct);
        return ToDto(history, events, c?.CurrentVerifiedFactSnapshotId);
    }

    /// <summary>Development assumption, pending owner confirmation. The assigned officer declares that C1 holds no parcel for this proposal. It is bound to the
    /// current verified facts (it goes stale when they change), replaces a confirmed parcel or an older declaration, and is idempotent.</summary>
    public async Task<CaseParcelLinkStateDto> DeclareNotCoveredAsync(Guid caseId, Guid actorId, DeclareNotCoveredByC1Request request, CancellationToken ct)
    {
        var leaseCase = await cases.GetByIdAsync(new(caseId), ct) ?? throw new LeaseCaseNotFoundException(caseId);
        await RequireAssignedOfficerAsync(caseId, actorId, ct);
        var history = await store.GetHistoryAsync(caseId, ct);
        var change = history.DeclareNotCovered(leaseCase.CurrentVerifiedFactSnapshotId, actorId, request.Reason, request.ExpectedRevision, clock.GetUtcNow().UtcDateTime);
        if (change is not null) await store.SaveAsync(change, ct);
        return await GetAsync(caseId, ct);
    }

    public async Task<CaseParcelLinkStateDto> ConfirmAsync(Guid caseId, Guid actorId, ConfirmCaseParcelLinkRequest request, CancellationToken ct)
    {
        await RequireCaseAsync(caseId, ct);
        await RequireAssignedOfficerAsync(caseId, actorId, ct);
        if (request.ParcelId == Guid.Empty) throw new ParcelLinkValidationException("A parcel id is required.");
        var history = await store.GetHistoryAsync(caseId, ct);
        // Validate the request against the current history first, so a stale revision or a missing reason fails before any C1 call.
        var change = history.Confirm(request.ParcelId, actorId, request.Reason, request.ExpectedRevision, clock.GetUtcNow().UtcDateTime);
        switch (await parcels.LookupAsync(request.ParcelId, ct))
        {
            case ParcelLookupResult.NotFound: throw new ParcelLinkValidationException("C1 has no parcel with this id.");
            case ParcelLookupResult.Unavailable: throw new InvalidOperationException("C1 could not be reached, so the parcel cannot be confirmed now. Try again later.");
        }
        if (screening is not null && !request.AcknowledgeStaleScreening)
        {
            var state = await screening.GetAsync(caseId, null, null, ct);
            if (state.LatestAssessment?.ParcelId is { } assessed && assessed != request.ParcelId)
                throw new ParcelLinkConflictException("Screening already has an assessment for a different parcel. Confirm that you will run screening again, then retry.");
        }
        await store.SaveAsync(change, ct);
        return await GetAsync(caseId, ct);
    }

    public async Task<CaseParcelLinkStateDto> RevokeAsync(Guid caseId, Guid actorId, RevokeCaseParcelLinkRequest request, CancellationToken ct)
    {
        await RequireCaseAsync(caseId, ct);
        await RequireAssignedOfficerAsync(caseId, actorId, ct);
        var history = await store.GetHistoryAsync(caseId, ct);
        await store.SaveAsync(history.Revoke(actorId, request.Reason, request.ExpectedRevision, clock.GetUtcNow().UtcDateTime), ct);
        return await GetAsync(caseId, ct);
    }

    /// <summary>The state a case is in: a confirmed parcel, a current "not covered by C1" declaration, a stale one, or none.</summary>
    public static string StateOf(CaseParcelLink? active, Guid? currentSnapshotId) => active switch
    {
        null => ParcelLinkStates.None,
        { IsNotCovered: false } => ParcelLinkStates.ParcelConfirmed,
        _ => currentSnapshotId is { } s && active.BoundSnapshotId == s ? ParcelLinkStates.NotCoveredByC1 : ParcelLinkStates.NotCoveredStale
    };

    private static CaseParcelLinkStateDto ToDto(CaseParcelLinkHistory history, IReadOnlyList<ParcelLinkAuditEvent> events, Guid? currentSnapshotId)
    {
        var active = history.Active;
        var state = StateOf(active, currentSnapshotId);
        return new(history.CaseId, history.Revision,
            active is { IsNotCovered: false } a ? new CaseParcelLinkDto(a.Id, a.ParcelId, a.ConfirmedByActorId, a.ConfirmedAtUtc, a.Reason, a.Source) : null,
            events.OrderBy(e => e.OccurredAtUtc).Select(e => new CaseParcelLinkEventDto(e.EventType, e.ActorId, e.PreviousParcelId, e.ParcelId, e.Reason, e.OccurredAtUtc)).ToList(),
            state,
            active is { IsNotCovered: true } n ? new CaseNotCoveredDto(n.Id, n.ConfirmedByActorId, n.ConfirmedAtUtc, n.Reason, n.BoundSnapshotId!.Value, state == ParcelLinkStates.NotCoveredStale) : null);
    }
}
