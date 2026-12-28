namespace StateLandGovernance.WorkflowGovernance.Presentation.Controllers;

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>Officer-confirmed link between a case and one C1 parcel. Reading and writing are for the officer assigned to the case.
/// The policy is the Standard-mode front gate; the assignment check inside <see cref="CaseParcelLinkService"/> is the real gate.</summary>
[ApiController]
[Authorize(Policy = "WorkflowGovernance.AssignedOfficer")]
[CaseManagementExceptionFilter]
[Route("api/workflow-governance/cases/{caseId:guid}/parcel-link")]
public sealed class CaseParcelLinkController(CaseParcelLinkService service) : ControllerBase
{
    private Guid ActorId() =>
        Guid.TryParse(User?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty
            ? id : throw new UnauthorizedAccessException("An authenticated actor identity is required.");

    [HttpGet]
    public async Task<IActionResult> Get(Guid caseId, CancellationToken ct)
    {
        await service.RequireAssignedOfficerAsync(caseId, ActorId(), ct);
        return Ok(await service.GetAsync(caseId, ct));
    }

    [HttpPut]
    public async Task<IActionResult> Put(Guid caseId, [FromBody] ConfirmCaseParcelLinkRequest request, CancellationToken ct) =>
        Ok(await service.ConfirmAsync(caseId, ActorId(), request, ct));

    /// <summary>"C1 has no parcel for this proposal." Same AssignedOfficer policy and assignment check as the parcel confirmation.</summary>
    [HttpPost("not-covered")]
    public async Task<IActionResult> DeclareNotCovered(Guid caseId, [FromBody] DeclareNotCoveredByC1Request request, CancellationToken ct) =>
        Ok(await service.DeclareNotCoveredAsync(caseId, ActorId(), request, ct));

    [HttpDelete]
    public async Task<IActionResult> Delete(Guid caseId, [FromBody] RevokeCaseParcelLinkRequest request, CancellationToken ct) =>
        Ok(await service.RevokeAsync(caseId, ActorId(), request, ct));
}
