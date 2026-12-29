using Microsoft.AspNetCore.Authorization;
using StateLandGovernance.Identity.Domain;

namespace StateLandGovernance.Api.Identity;

public static class IdentityPolicies
{
    public const string UsersManage = "Identity.UsersManage";
}

public sealed class PermissionRequirement(params string[] permissions) : IAuthorizationRequirement
{
    public IReadOnlyList<string> Permissions { get; } = permissions;
}

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var perms = context.User.FindAll("permission").Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
        if (perms.Contains(PlatformPermissions.Admin) ||
            requirement.Permissions.Any(p => perms.Contains(p)))
        {
            context.Succeed(requirement);
        }
        return Task.CompletedTask;
    }
}