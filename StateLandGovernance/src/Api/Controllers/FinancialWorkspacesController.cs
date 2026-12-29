using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using StateLandGovernance.LeaseFeasibility.Application.Interfaces;

namespace StateLandGovernance.Api.Controllers;

[ApiController]
[Route("api/lease-feasibility/workspaces/{id:guid}")]
public sealed class FinancialWorkspacesController(IFinancialWorkspaceStore store, TimeProvider timeProvider) : ControllerBase
{
    private const int MaximumBytes = 2 * 1024 * 1024;

    // 204 means nothing has been saved under this ID yet.
    [HttpGet]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var state = await store.GetAsync(id, cancellationToken);
        return state == null ? NoContent() : Content(state, "application/json");
    }

    [HttpPut]
    [RequestSizeLimit(MaximumBytes)]
    public async Task<IActionResult> Save(Guid id, [FromBody] JsonElement state, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty || state.ValueKind != JsonValueKind.Object)
            return Problem(statusCode: 400, detail: "Send the saved Component 2 state as a JSON object.");
        var savedAt = timeProvider.GetUtcNow();
        await store.SaveAsync(id, state.GetRawText(), savedAt, cancellationToken);
        return Ok(new { savedAt });
    }
}
