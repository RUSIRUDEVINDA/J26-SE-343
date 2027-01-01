using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using StateLandGovernance.LeaseFileWorkspace.Application;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure;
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

    [HttpPost("files")]
    [ProducesResponseType(typeof(LeaseFileDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<LeaseFileDetailDto>> CreateFile(
        [FromBody] CreateLeaseFileDto? create,
        CancellationToken cancellationToken)
    {
        if (create is null)
        {
            return BadRequest(new { detail = "Request body is required." });
        }

        try
        {
            var file = await _service.CreateFileAsync(create, cancellationToken);
            return CreatedAtAction(nameof(GetFile), new { fileId = file.Id }, file);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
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

    [HttpGet("files/{fileId}/attachments")]
    [ProducesResponseType(typeof(LeaseFileAttachmentsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LeaseFileAttachmentsDto>> ListAttachments(
        string fileId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _service.ListAttachmentsAsync(fileId, cancellationToken));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("files/{fileId}/checklist-items/{itemId}/attachments")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ChecklistAttachmentMetaDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChecklistAttachmentMetaDto>> UploadAttachment(
        string fileId,
        string itemId,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length <= 0)
        {
            return BadRequest(new { detail = "A file is required." });
        }

        try
        {
            var actorId = LeaseFileWorkspaceActor.Resolve(HttpContext, _environment);
            await using var stream = file.OpenReadStream();
            using var memory = new MemoryStream();
            var buffer = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                if (memory.Length + read > LeaseFileWorkspaceService.MaxAttachmentBytes)
                {
                    return BadRequest(new { detail = "File exceeds the maximum attachment size." });
                }

                await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }

            var meta = await _service.UploadAttachmentAsync(
                fileId,
                itemId,
                actorId,
                file.FileName,
                file.ContentType ?? "application/octet-stream",
                memory.ToArray(),
                cancellationToken);
            return Ok(meta);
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

    [HttpGet("files/{fileId}/attachments/{attachmentId:guid}")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadAttachment(
        string fileId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var payload = await _service.OpenAttachmentAsync(fileId, attachmentId, cancellationToken);
        return payload is null
            ? NotFound()
            : File(payload.Value.Content, payload.Value.ContentType, payload.Value.FileName);
    }

    [HttpDelete("files/{fileId}/attachments/{attachmentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAttachment(
        string fileId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _service.DeleteAttachmentAsync(fileId, attachmentId, cancellationToken);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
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