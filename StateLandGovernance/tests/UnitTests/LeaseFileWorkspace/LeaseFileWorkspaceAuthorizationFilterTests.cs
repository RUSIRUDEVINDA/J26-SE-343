using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using StateLandGovernance.LeaseFileWorkspace.Presentation.Filters;

namespace StateLandGovernance.UnitTests.LeaseFileWorkspace;

public sealed class LeaseFileWorkspaceAuthorizationFilterTests
{
    [Fact]
    public void Development_allows_anonymous()
    {
        var filter = new LeaseFileWorkspaceAuthorizationFilter(new DevHost());
        var context = CreateContext(authenticated: false);
        filter.OnAuthorization(context);
        Assert.Null(context.Result);
    }

    [Fact]
    public void Production_denies_anonymous()
    {
        var filter = new LeaseFileWorkspaceAuthorizationFilter(new ProdHost());
        var context = CreateContext(authenticated: false);
        filter.OnAuthorization(context);
        Assert.IsType<UnauthorizedResult>(context.Result);
    }

    private static AuthorizationFilterContext CreateContext(bool authenticated)
    {
        var http = new DefaultHttpContext();
        if (authenticated)
        {
            http.User = new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity(
                    new[] { new System.Security.Claims.Claim("sub", "user") },
                    "auth"));
        }

        return new AuthorizationFilterContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()),
            []);
    }

    private sealed class DevHost : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            null!;
    }

    private sealed class ProdHost : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            null!;
    }
}