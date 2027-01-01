using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Hosting;

namespace StateLandGovernance.LeaseFileWorkspace.Presentation.Filters;

public sealed class LeaseFileWorkspaceAuthorizationFilter(IHostEnvironment environment)
    : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (environment.IsDevelopment())
        {
            return;
        }

        var user = context.HttpContext.User;
        if (!user.Identity?.IsAuthenticated ?? true)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        if (user.IsInRole("Officer") || user.IsInRole("LandOfficer"))
        {
            return;
        }

        context.Result = new ForbidResult();
    }
}