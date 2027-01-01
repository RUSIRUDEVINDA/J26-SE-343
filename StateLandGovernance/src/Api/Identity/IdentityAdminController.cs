using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Services;

namespace StateLandGovernance.Api.Identity;

[ApiController]
[Route("api/identity/admin")]
[EnableCors(IdentityHostRegistration.CorsPolicy)]
[Authorize(Policy = IdentityPolicies.UsersManage)]
public sealed class IdentityAdminController(
    IdentityAdministration administration,
    PermissionService permissions,
    IdentityService identity) : ControllerBase
{
    public sealed record CreateOfficerRequest(
        string? Email,
        string? Username,
        string? DisplayName,
        string? InstitutionCode,
        string? DisplayRole,
        string? HomePath,
        string? Password,
        string[]? Permissions);

    public sealed record SetPermissionsRequest(string[] Permissions);

    public sealed record ResetPasswordRequest(string? Password, bool MustChange = true);

    public sealed record UpdateUserBody(
        string? DisplayName,
        string? DisplayRole,
        string? InstitutionCode,
        string[]? Permissions);

    [HttpGet("users")]
    public async Task<IActionResult> ListUsers(CancellationToken ct)
    {
        var users = await administration.ListUsersAsync(ct);
        var payload = new List<object>();
        foreach (var user in users)
        {
            var perms = await permissions.GetActivePermissionsAsync(user.Id, ct);
            payload.Add(new
            {
                user.Id,
                user.Username,
                user.Email,
                user.DisplayName,
                displayRole = user.DisplayRole,
                user.Role,
                user.InstitutionCode,
                user.Status,
                user.MustChangePassword,
                user.Locked,
                permissions = perms,
            });
        }
        return Ok(payload);
    }

    [HttpPost("users")]
    public async Task<IActionResult> CreateOfficer([FromBody] CreateOfficerRequest request, CancellationToken ct)
    {
        var email = (request.Email ?? request.Username ?? "").Trim();
        var username = (request.Username ?? email).Trim();
        if (email.Length == 0 || username.Length == 0)
            return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid request", Detail = "Email and username are required." });

        var autoPassword = string.IsNullOrWhiteSpace(request.Password);
        var password = autoPassword ? Guid.NewGuid().ToString("N") + "Aa1!" : request.Password!.Trim();
        try
        {
            var grants = (request.Permissions ?? [])
                .Where(PlatformPermissions.IsValid)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var user = await administration.CreateUserAsync(
                new NewUser(null, username, request.DisplayName ?? username, IdentityRoles.Officer,
                    request.InstitutionCode, request.DisplayRole, request.HomePath, email),
                password,
                Actor(),
                grants,
                mustChangePassword: autoPassword,
                ct);
            return Created($"/api/identity/admin/users/{user.Id}", new
            {
                user.Id,
                user.Username,
                user.Email,
                temporaryPassword = autoPassword ? password : null,
                mustChangePassword = autoPassword,
            });
        }
        catch (IdentityAdminException ex)
        {
            return BadRequest(new ProblemDetails { Status = 400, Title = "Could not create user", Detail = ex.Message });
        }
    }

    [HttpPut("users/{userId:guid}")]
    public async Task<IActionResult> UpdateUser(Guid userId, [FromBody] UpdateUserBody request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.DisplayName))
            return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid request", Detail = "Display name is required." });
        try
        {
            await administration.UpdateUserAsync(
                userId,
                new UpdateUserRequest(request.DisplayName.Trim(), request.DisplayRole, request.InstitutionCode),
                Actor(),
                ct);
            if (request.Permissions != null)
            {
                var grants = request.Permissions.Where(PlatformPermissions.IsValid).Distinct(StringComparer.Ordinal).ToArray();
                var target = await administration.FindByIdAsync(userId, ct);
                if (target != null && grants.Contains(PlatformPermissions.Admin) &&
                    !User.FindAll("permission").Any(c => c.Value == PlatformPermissions.Admin))
                {
                    return BadRequest(new ProblemDetails { Status = 400, Title = "Not allowed", Detail = "Only a platform administrator can grant platform.admin." });
                }
                await permissions.SetPermissionsAsync(userId, grants, Actor(), ct);
            }
            return NoContent();
        }
        catch (IdentityAdminException ex)
        {
            return BadRequest(new ProblemDetails { Status = 400, Title = "Could not update user", Detail = ex.Message });
        }
    }

    [HttpPut("users/{userId:guid}/permissions")]
    public async Task<IActionResult> SetPermissions(Guid userId, [FromBody] SetPermissionsRequest request, CancellationToken ct)
    {
        try
        {
            await permissions.SetPermissionsAsync(userId, request.Permissions ?? [], Actor(), ct);
            return NoContent();
        }
        catch (IdentityAdminException ex)
        {
            return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid permissions", Detail = ex.Message });
        }
    }

    [HttpPost("users/{userId:guid}/disable")]
    public async Task<IActionResult> Disable(Guid userId, CancellationToken ct)
    {
        var user = await administration.FindByIdAsync(userId, ct);
        if (user == null) return NotFound();
        await administration.SetActiveAsync(user.Username, false, Actor(), ct);
        return NoContent();
    }

    [HttpPost("users/{userId:guid}/enable")]
    public async Task<IActionResult> Enable(Guid userId, CancellationToken ct)
    {
        var user = await administration.FindByIdAsync(userId, ct);
        if (user == null) return NotFound();
        await administration.SetActiveAsync(user.Username, true, Actor(), ct);
        return NoContent();
    }

    [HttpPost("users/{userId:guid}/reset-password")]
    public async Task<IActionResult> ResetPassword(Guid userId, [FromBody] ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await administration.FindByIdAsync(userId, ct);
        if (user == null) return NotFound();
        var password = request.Password ?? Guid.NewGuid().ToString("N") + "Aa1!";
        try
        {
            await administration.ResetPasswordAsync(user.Username, password, request.MustChange, Actor(), ct);
            return Ok(new { temporaryPassword = request.Password == null ? password : null });
        }
        catch (IdentityAdminException ex)
        {
            return BadRequest(new ProblemDetails { Status = 400, Title = "Password not accepted", Detail = ex.Message });
        }
    }

    [HttpGet("permission-catalog")]
    public IActionResult Catalog() => Ok(PlatformPermissions.All.OrderBy(p => p, StringComparer.Ordinal));

    private string Actor() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub") ?? "admin-api";
}