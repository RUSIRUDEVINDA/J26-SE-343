using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using StateLandGovernance.GovernanceIntelligence.Application.OfficerFlows;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence.Entities;

namespace StateLandGovernance.GovernanceIntelligence.Infrastructure.Repositories;

/// <summary>Append-only: a correction is a new revision, so earlier answers are kept.</summary>
public sealed class CaseEvidenceReviewStore(GovernanceIntelligenceDbContext db, TimeProvider? time = null) : ICaseEvidenceReviewStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<CaseEvidenceReview?> ReadLatestAsync(Guid caseId, Guid parcelId, CancellationToken ct)
    {
        var row = await db.Set<CaseEvidenceReviewEntity>().AsNoTracking()
            .Where(x => x.CaseId == caseId && x.ParcelId == parcelId)
            .OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);
        return row is null ? null : View(row);
    }

    public async Task<CaseEvidenceReview> AppendAsync(Guid caseId, Guid parcelId, Guid reviewerActorId, CaseEvidenceReviewInput input, CancellationToken ct)
    {
        if (caseId == Guid.Empty || parcelId == Guid.Empty || reviewerActorId == Guid.Empty)
            throw new ArgumentException("Case, parcel and reviewer are required.");
        CaseEvidenceReviewRules.Validate(input);
        var latest = await ReadLatestAsync(caseId, parcelId, ct);
        if ((latest?.Revision ?? 0) != input.ExpectedRevision) throw new CaseEvidenceReviewConflictException();
        var payload = JsonSerializer.Serialize(input, Json);
        var row = new CaseEvidenceReviewEntity
        {
            Id = Guid.NewGuid(), CaseId = caseId, ParcelId = parcelId, Revision = input.ExpectedRevision + 1,
            ReviewerActorId = reviewerActorId, CreatedAtUtc = (time ?? TimeProvider.System).GetUtcNow(),
            PayloadJson = payload, PayloadSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant()
        };
        db.Add(row);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new CaseEvidenceReviewConflictException();
        }
        return View(row);
    }

    private static CaseEvidenceReview View(CaseEvidenceReviewEntity row) => new(row.Id, row.CaseId, row.ParcelId, row.Revision,
        row.ReviewerActorId, row.CreatedAtUtc, JsonSerializer.Deserialize<CaseEvidenceReviewInput>(row.PayloadJson, Json)!, row.PayloadSha256);
}
