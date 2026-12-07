using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using StateLandGovernance.LeaseFileWorkspace.Application;
using StateLandGovernance.LeaseFileWorkspace.Presentation.Filters;

namespace StateLandGovernance.LeaseFileWorkspace.Presentation.Controllers;

[ApiController]
[Route("api/v1/lease-file-workspace")]
[ServiceFilter(typeof(LeaseFileWorkspaceAuthorizationFilter))]
[Produces("application/json")]
public sealed class LeaseFileWorkspaceController : ControllerBase
{
    private readonly ILeaseFileWorkspaceService _service;
    private readonly IHostEnvironment _environment;

    public LeaseFileWorkspaceController(
        ILeaseFileWorkspaceService service,
        IHostEnvironment environment)
    {
        _service = service;
        _environment = environment;
    }

    [HttpGet("capabilities")]
    [ProducesResponseType(typeof(LeaseFileWorkspaceCapabilitiesDto), StatusCodes.Status200OK)]
    public ActionResult<LeaseFileWorkspaceCapabilitiesDto> GetCapabilities() =>
        Ok(new LeaseFileWorkspaceCapabilitiesDto(true, "postgres"));

    [HttpGet("files")]
    [ProducesResponseType(typeof(IReadOnlyList<LeaseFileSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LeaseFileSummaryDto>>> SearchFiles(
        [FromQuery] string? id,
        [FromQuery] string? name,
        [FromQuery] string? leadFile,
        [FromQuery] string? district,
        [FromQuery] string? ds,
        CancellationToken cancellationToken)
    {
        var results = await _service.SearchFilesAsync(
            new LeaseFileSearchQueryDto(id, name, leadFile, district, ds),
            cancellationToken);
        return Ok(results);
    }

    [HttpGet("files/{fileId}")]
    [ProducesResponseType(typeof(LeaseFileDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LeaseFileDetailDto>> GetFile(
        string fileId,
        CancellationToken cancellationToken)
    {
        var file = await _service.GetFileAsync(fileId, cancellationToken);
        return file is null ? NotFound() : Ok(file);
    }

    [HttpGet("files/{fileId}/workflow")]
    [ProducesResponseType(typeof(LeaseFileWorkflowDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LeaseFileWorkflowDto>> GetWorkflow(
        string fileId,
        CancellationToken cancellationToken)
    {
        try
        {
            var actorId = LeaseFileWorkspaceActor.Resolve(HttpContext, _environment);
            return Ok(await _service.GetWorkflowAsync(fileId, actorId, cancellationToken));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
    }

    [HttpPut("files/{fileId}/workflow")]
    [ProducesResponseType(typeof(LeaseFileWorkflowDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LeaseFileWorkflowDto>> PutWorkflow(
        string fileId,
        [FromBody] UpdateLeaseFileWorkflowDto? update,
        CancellationToken cancellationToken)
    {
        if (update is null)
        {
            return BadRequest(new { detail = "Request body is required." });
        }

        try
        {
            var actorId = LeaseFileWorkspaceActor.Resolve(HttpContext, _environment);
            var workflow = await _service.UpsertWorkflowAsync(
                fileId,
                actorId,
                update,
                cancellationToken);
            return Ok(workflow);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
    }
}