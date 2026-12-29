using System.Data.Common;
using System.Text.Json;
using Npgsql;
using StateLandGovernance.GovernanceIntelligence.Application.OfficerFlows;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;

namespace StateLandGovernance.Api.Security;

/// <summary>
/// Screening evidence from the assigned officer's recorded review, with parcel overlap and competing
/// requests read from Component 1. Without a review, the earlier research providers apply unchanged.
/// A review never binds a case to a parcel: that is Component 3's confirmed link.
/// </summary>
public sealed class OfficerReviewedScreeningEvidence(C1ResearchScreeningEvidence fallback, IServiceProvider services) : IScreeningEvidenceProvider
{
    public async Task<ScreeningEvidenceContext> ReadAsync(Guid caseId, Guid? parcelId, CancellationToken cancellationToken)
    {
        var store = services.GetService<ICaseEvidenceReviewStore>();
        CaseEvidenceReview? review = null;
        if (store is not null && parcelId is { } parcel)
        {
            try { review = await store.ReadLatestAsync(caseId, parcel, cancellationToken); }
            // The table does not exist until the AddCaseEvidenceReviews migration is applied.
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable) { }
        }
        if (review is null) return await fallback.ReadAsync(caseId, parcelId, cancellationToken);

        var missing = CaseEvidenceReviewRules.Missing(review.Input);
        if (missing.Count > 0)
            return Unavailable($"The officer evidence review is incomplete. Not checked: {string.Join(", ", missing)}.");

        C1ParcelFindings findings;
        try { findings = await C1ResearchScreeningEvidence.ReadParcelAsync(services, review.ParcelId, cancellationToken); }
        catch (Exception e) when (e is DbException or InvalidOperationException)
        {
            return Unavailable("Component 1 parcel overlap and lease-interest records could not be read; unknown is not absence.");
        }
        return Build(review, findings);
    }

    public static ScreeningEvidenceContext Build(CaseEvidenceReview review, C1ParcelFindings findings)
    {
        var input = review.Input;
        var source = $"Officer evidence review revision {review.Revision}, recorded {review.CreatedAtUtc:yyyy-MM-dd} (record {review.Id:D}, sha256 {review.Sha256}). "
            + "Parcel overlap and competing lease-interest requests are from Component 1. Sources: "
            + string.Join("; ", CaseEvidenceReviewRules.Answers(input).Select(a => $"{a.Name}: {a.Answer.Source!.Trim()}")
                .Concat(CaseEvidenceReviewRules.Lists(input).Select(l => $"{l.Name}: {l.Source!.Trim()}")));
        var governance = new GovernanceEvidence(source,
            input.LegalDispute.Value, input.UnauthorizedOccupation.Value, input.Objection.Value,
            input.FamilyOrInheritanceClaim.Value, input.PriorActivity.Value,
            input.Complaints.Items ?? [], findings.ConcurrentApplications);
        var spatial = new SpatialReviewEvidence(source, findings.HasOverlappingParcels,
            input.AdjacentLeases.Items ?? [], input.SpatialConstraints.Items ?? []);
        return new ScreeningEvidenceContext($"OFFICER-REVIEW:{review.Revision}:{review.Sha256}",
            JsonSerializer.Serialize(governance, CaseScreeningService.JsonOptions),
            JsonSerializer.Serialize(spatial, CaseScreeningService.JsonOptions), []);
    }

    private static ScreeningEvidenceContext Unavailable(string reason) => new(null, null, null, [reason]);
}
