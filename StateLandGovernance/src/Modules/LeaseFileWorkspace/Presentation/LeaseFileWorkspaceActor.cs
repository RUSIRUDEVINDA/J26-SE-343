using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace StateLandGovernance.LeaseFileWorkspace.Presentation;

public static class LeaseFileWorkspaceActor
{
    public const string ActorHeaderName = "X-Lease-File-Workspace-Actor";

    public static string Resolve(HttpContext httpContext, IHostEnvironment environment)
    {
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            return httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? httpContext.User.Identity.Name
                ?? "authenticated-unknown";
        }

        if (environment.IsDevelopment())
        {
            var header = httpContext.Request.Headers[ActorHeaderName].FirstOrDefault();
            return string.IsNullOrWhiteSpace(header) ? "anonymous-dev" : header.Trim();
        }

        throw new UnauthorizedAccessException(
            "Lease file workspace requires authentication outside Development.");
    }
}