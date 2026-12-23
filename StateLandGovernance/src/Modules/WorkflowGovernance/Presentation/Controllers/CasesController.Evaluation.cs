using Microsoft.AspNetCore.Authorization;
namespace StateLandGovernance.WorkflowGovernance.Presentation.Controllers;

using Microsoft.AspNetCore.Mvc;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;

public sealed partial class CasesController
{
    [Authorize(Policy = "WorkflowGovernance.Officer")]
    [HttpGet("{caseId:guid}/evaluations")]
    public async Task<IActionResult> ListEvaluations(Guid caseId, [FromServices] IEvaluationRunStore store, CancellationToken ct)
    {
        if (!IsOfficer()) return StatusCode(403);
        return Ok(await store.ListForCaseAsync(caseId, ct));
    }

    [Authorize(Policy = "WorkflowGovernance.Officer")]
    [HttpGet("{caseId:guid}/evaluations/{evaluationRunId:guid}")]
    public async Task<IActionResult> GetEvaluation(Guid caseId, Guid evaluationRunId, [FromServices] IEvaluationRunStore store, CancellationToken ct)
    {
        if (!IsOfficer()) return StatusCode(403);
        var result = await store.GetAsync(caseId, evaluationRunId, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [Authorize(Policy = "WorkflowGovernance.Officer")]
    [HttpPost("{caseId:guid}/evaluations")]
    public async Task<IActionResult> CreateEvaluation(Guid caseId, [FromBody] CreateEvaluationRunRequest request,
        [FromServices] IEvaluationRunStore store, CancellationToken ct)
    {
        if (!IsOfficer()) return StatusCode(403);
        try { return Ok(await store.CreateAsync(caseId, request, ResolveActorId(), ct)); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { error = ex.Message }); }
    }
}
