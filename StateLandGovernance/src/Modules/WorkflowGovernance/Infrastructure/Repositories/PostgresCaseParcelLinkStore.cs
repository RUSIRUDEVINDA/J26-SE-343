namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.ParcelLinks;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Entities;

public sealed class PostgresCaseParcelLinkStore(WorkflowGovernanceDbContext db) : ICaseParcelLinkStore
{
    private static CaseParcelLink ToDomain(CaseParcelLinkEntity x) => new(x.Id, x.CaseId, x.ParcelId, x.ConfirmedByActorId,
        DateTime.SpecifyKind(x.ConfirmedAtUtc, DateTimeKind.Utc), x.Reason, x.Source, x.SupersedesLinkId, x.RowVersion,
        x.RevokedAtUtc is { } r ? DateTime.SpecifyKind(r, DateTimeKind.Utc) : null, x.RevokedBy);

    public async Task<CaseParcelLink?> GetActiveAsync(Guid caseId, CancellationToken ct = default)
    {
        var row = await db.CaseParcelLinks.AsNoTracking().SingleOrDefaultAsync(x => x.CaseId == caseId && x.RevokedAtUtc == null, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<CaseParcelLinkHistory> GetHistoryAsync(Guid caseId, CancellationToken ct = default) =>
        new(caseId, (await db.CaseParcelLinks.AsNoTracking().Where(x => x.CaseId == caseId).ToListAsync(ct)).Select(ToDomain));

    public async Task<IReadOnlyList<ParcelLinkAuditEvent>> ListEventsAsync(Guid caseId, CancellationToken ct = default) =>
        (await db.CaseParcelLinkEvents.AsNoTracking().Where(x => x.CaseId == caseId).OrderBy(x => x.OccurredAtUtc).ToListAsync(ct))
            .Select(e => new ParcelLinkAuditEvent(e.Id, e.CaseId, e.LinkId, e.EventType, e.ActorId, e.PreviousParcelId, e.ParcelId, e.Reason,
                DateTime.SpecifyKind(e.OccurredAtUtc, DateTimeKind.Utc))).ToList();

    public async Task SaveAsync(ParcelLinkChange change, CancellationToken ct = default)
    {
        if (change.RevokedLink is { } revoked)
        {
            var row = await db.CaseParcelLinks.SingleOrDefaultAsync(x => x.Id == revoked.Id && x.RevokedAtUtc == null, ct)
                ?? throw new ParcelLinkConflictException("The parcel link changed while you were saving. Reload and try again.");
            row.RevokedAtUtc = revoked.RevokedAtUtc; row.RevokedBy = revoked.RevokedBy;
        }
        if (change.NewLink is { } l)
            db.CaseParcelLinks.Add(new CaseParcelLinkEntity { Id = l.Id, CaseId = l.CaseId, ParcelId = l.ParcelId, ConfirmedByActorId = l.ConfirmedByActorId,
                ConfirmedAtUtc = l.ConfirmedAtUtc, Reason = l.Reason, Source = l.Source, SupersedesLinkId = l.SupersedesLinkId, RowVersion = l.RowVersion });
        var e = change.Event;
        db.CaseParcelLinkEvents.Add(new CaseParcelLinkEventEntity { Id = e.Id, CaseId = e.CaseId, LinkId = e.LinkId, EventType = e.EventType,
            ActorId = e.ActorId, PreviousParcelId = e.PreviousParcelId, ParcelId = e.ParcelId, Reason = e.Reason, OccurredAtUtc = e.OccurredAtUtc });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException?.GetType().Name == "PostgresException")
        {
            // The unique indexes on (case, active) and (case, row_version) turn a lost race into a clear conflict.
            throw new ParcelLinkConflictException("The parcel link changed while you were saving. Reload and try again.");
        }
    }
}
