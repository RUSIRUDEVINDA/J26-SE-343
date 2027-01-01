using Microsoft.AspNetCore.Authorization;
namespace StateLandGovernance.WorkflowGovernance.Presentation.Controllers;
using Microsoft.AspNetCore.Mvc;
using StateLandGovernance.WorkflowGovernance.Application.Commands;

public sealed partial class CasesController
{
    /// <summary>The caller's own institution names, from the institution claim. Aliases are resolved by the service.</summary>
    private string[] CallerInstitutions() => User.FindAll("institution").Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToArray();

    /// <summary>Stages across cases that belong to the caller's institution only. Read-only; decisions use the existing decide action.</summary>
    [Authorize(Policy = "WorkflowGovernance.Institution")]
    [HttpGet("institution-inbox")]
    public async Task<IActionResult> InstitutionInbox([FromQuery] string? filter, [FromServices] WorkflowInboxService service, CancellationToken ct)
    {
        var institutions = CallerInstitutions();
        if (!Security.InboxAccess.Allowed(User)) return StatusCode(403);   // not IsOfficer(): see InboxAccess for why
        return Ok(await service.ListAsync(institutions, filter, DateTime.UtcNow, ct));
    }

    /// <summary>The documents the caller's institution must submit, from the supplied project catalogue.</summary>
    [Authorize(Policy = "WorkflowGovernance.Institution")]
    [HttpGet("institution-documents")]
    public IActionResult InstitutionDocuments()
    {
        var institutions = CallerInstitutions();
        if (!Security.InboxAccess.Allowed(User)) return StatusCode(403);
        var codes = institutions.Select(InstitutionAliases.CatalogueCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Ok(ProjectFulfillmentService.Catalogue.Where(o => codes.Contains(o.Institution))
            .Select(o => new { o.Code, o.Title, o.TitlePending, o.Applicability, institution = o.Institution }));
    }
}
