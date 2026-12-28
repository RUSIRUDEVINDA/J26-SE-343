using System.Data.Common;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using StateLandGovernance.Api.Security;
using StateLandGovernance.GovernanceIntelligence.Application.OfficerFlows;

namespace StateLandGovernance.Api.Controllers;

/// <summary>Only the officer currently assigned to the case may read or record its evidence review.</summary>
[ApiController, Authorize(Roles = "Officer"), Route("api/governance-intelligence/cases/{caseId:guid}/parcels/{parcelId:guid}/evidence-review")]
public sealed class CaseEvidenceReviewController(IServiceProvider services) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Get(Guid caseId, Guid parcelId, CancellationToken ct) => Execute(caseId, async (store, _) =>
    {
        var review = await store.ReadLatestAsync(caseId, parcelId, ct);
        object? component1 = null;
        try
        {
            var findings = await C1ResearchScreeningEvidence.ReadParcelAsync(services, parcelId, ct);
            component1 = new { findings.HasOverlappingParcels, competingRequests = findings.ConcurrentApplications.Count };
        }
        catch (Exception e) when (e is DbException or InvalidOperationException) { /* shown as unavailable, never as "none" */ }
        return Ok(new { review, missing = review is null ? null : CaseEvidenceReviewRules.Missing(review.Input), component1 });
    });

    [HttpPost]
    public Task<IActionResult> Post(Guid caseId, Guid parcelId, CaseEvidenceReviewInput input, CancellationToken ct) => Execute(caseId, async (store, actor) =>
    {
        var review = await store.AppendAsync(caseId, parcelId, actor, input, ct);
        return Ok(new { review, missing = CaseEvidenceReviewRules.Missing(review.Input) });
    });

    private async Task<IActionResult> Execute(Guid caseId, Func<ICaseEvidenceReviewStore, Guid, Task<IActionResult>> action)
    {
        if (!User.HasClaim("authority_case_id", caseId.ToString("D")) || !User.HasClaim("capability", "CaseWorkspaceReviewer")
            || !Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var actor) || actor == Guid.Empty)
            return StatusCode(StatusCodes.Status403Forbidden);
        var store = services.GetService<ICaseEvidenceReviewStore>();
        if (store is null) return Problem(statusCode: 503, title: "Evidence reviews need the Component 4 database.");
        try { return await action(store, actor); }
        catch (CaseEvidenceReviewConflictException) { return Conflict(new { message = "A newer review was saved. Reload before saving again." }); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            return Problem(statusCode: 503, title: "The evidence review migration has not been applied to this database.");
        }
    }
}
