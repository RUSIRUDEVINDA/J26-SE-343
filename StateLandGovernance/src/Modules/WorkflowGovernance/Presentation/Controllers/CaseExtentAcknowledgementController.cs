namespace StateLandGovernance.WorkflowGovernance.Presentation.Controllers;

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>
/// An officer acknowledges that the proposal's extent differs from the confirmed parcel's by more than the tolerance (who, when, why).
/// Only the officer assigned to the case may do it: same policy and same assignment check as the parcel link. Development assumption,
/// pending owner confirmation.
/// </summary>
[ApiController]
[Authorize(Policy = "WorkflowGovernance.AssignedOfficer")]
[CaseManagementExceptionFilter]
[Route("api/workflow-governance/cases/{caseId:guid}/screening/extent-acknowledgement")]
public sealed class CaseExtentAcknowledgementController(CaseParcelLinkService assignment, CaseScreeningService screening) : ControllerBase
{
    private Guid ActorId() =>
        Guid.TryParse(User?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty
            ? id : throw new UnauthorizedAccessException("An authenticated actor identity is required.");

    [HttpPost]
    public async Task<IActionResult> Post(Guid caseId, [FromBody] AcknowledgeExtentRequest request, CancellationToken ct)
    {
        var actor = ActorId();
        await assignment.RequireAssignedOfficerAsync(caseId, actor, ct);
        try { return Ok(await screening.AcknowledgeExtentAsync(caseId, request, actor, ct)); }
        catch (ArgumentException ex) { return BadRequest(new { status = 400, title = "Reason required", detail = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { status = 409, title = "Nothing to acknowledge", detail = ex.Message }); }
    }
}
