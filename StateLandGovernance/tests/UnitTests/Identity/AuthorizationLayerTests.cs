using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using StateLandGovernance.Api.Identity;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Services;
using StateLandGovernance.LandIntelligence.Presentation.Security;
using StateLandGovernance.WorkflowGovernance.Presentation.Controllers;
using System.Reflection;

namespace StateLandGovernance.UnitTests.Identity;

/// <summary>Phase 5: tells apart a 403 produced by the authorization POLICY from one produced by the
/// in-handler check. The marker lives only in this test host (a test-only
/// <see cref="IAuthorizationMiddlewareResultHandler"/>); no production file carries it.
/// The policy decision is a pure function of the policy name and the caller's claims, so one verdict per
/// (policy, principal) pair covers every controller action that carries that policy
/// (the action to policy mapping is asserted by <see cref="AuthorizationMatrixTests"/>).</summary>
public sealed class AuthorizationLayerTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    public const string LayerHeader = "X-Test-Authz-Layer";
    private const string InstitutionHeader = "X-Test-Institution";

    /// <summary>Test-only: records that the authorization middleware itself denied the request.</summary>
    private sealed class MarkingResultHandler : IAuthorizationMiddlewareResultHandler
    {
        private readonly AuthorizationMiddlewareResultHandler inner = new();
        public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy,
            PolicyAuthorizationResult result)
        {
            if (!result.Succeeded) context.Response.Headers[LayerHeader] = "policy";
            return inner.HandleAsync(next, context, policy, result);
        }
    }

    /// <summary>Test-only stand-in for the grant-driven institution claim that
    /// WorkflowAssignmentClaimsTransformation adds in the real host.</summary>
    private sealed class TestInstitutionClaims(IHttpContextAccessor accessor) : IClaimsTransformation
    {
        public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
        {
            if (principal.Identity is ClaimsIdentity { IsAuthenticated: true } id
                && accessor.HttpContext?.Request.Headers[InstitutionHeader].ToString() is { Length: > 0 } institution
                && !principal.HasClaim(c => c.Type == "institution"))
                id.AddClaim(new Claim("institution", institution));
            return Task.FromResult(principal);
        }
    }

    private static readonly (string Name, string Policy)[] Policies =
    [
        ("Authenticated", WorkflowPolicies.Authenticated), ("Officer", WorkflowPolicies.Officer),
        ("Institution", WorkflowPolicies.Institution), ("Applicant", WorkflowPolicies.Applicant),
    ];

    private async Task<(WebApplication App, HttpClient Client, string Key)> StartAsync()
    {
        var key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        var settings = new Dictionary<string, string?>
        {
            ["Identity:Mode"] = nameof(IdentityMode.Standard),
            ["ConnectionStrings:Identity"] = fixture.ConnectionString,
            ["LandIntelligence:Authentication:JwtSigningKeyBase64"] = key,
        };
        foreach (var flag in StandardModeHardening.BypassFlags) settings[flag] = "false";
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddLandIntelligenceAuthentication(builder.Configuration, builder.Environment);
        builder.Services.AddIdentityHost(builder.Configuration);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton<IClaimsTransformation, TestInstitutionClaims>();
        // test-only marker, registered after the host so it replaces the default handler
        builder.Services.Replace(ServiceDescriptor.Singleton<IAuthorizationMiddlewareResultHandler, MarkingResultHandler>());
        var app = builder.Build();
        app.UseRouting();
        app.UseStandardIdentityHardening();
        app.UseAuthentication();
        app.UseAuthorization();
        foreach (var (name, policy) in Policies)
            app.MapGet("/layer/" + name, (HttpContext c) =>
            {
                c.Response.Headers[LayerHeader] = "handler";   // only reached when the policy allowed the call
                return Results.Ok(name);
            }).RequireAuthorization(policy);
        // a stub shaped like the in-handler checks (IsOfficer / InstitutionActor / owner checks)
        app.MapGet("/layer/HandlerDenies", (HttpContext c) =>
        {
            c.Response.Headers[LayerHeader] = "handler";
            return Results.StatusCode(403);
        }).RequireAuthorization(WorkflowPolicies.Authenticated);
        await app.StartAsync();
        return (app, app.GetTestClient(), key);
    }

    private static async Task<(HttpStatusCode Status, string? Layer)> ProbeAsync(HttpClient client, string path,
        string? bearer, string? institution = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (bearer != null) request.Headers.Authorization = new("Bearer", bearer);
        if (institution != null) request.Headers.Add(InstitutionHeader, institution);
        using var response = await client.SendAsync(request);
        return (response.StatusCode,
            response.Headers.TryGetValues(LayerHeader, out var v) ? string.Join(",", v) : null);
    }

    [RequiresPostgresFact]
    public async Task Every_403_is_attributed_to_the_policy_or_to_the_handler()
    {
        var (app, client, _) = await StartAsync();
        await using var _app = app;
        await using var scope = app.Services.CreateAsyncScope();
        var admin = scope.ServiceProvider.GetRequiredService<IdentityAdministration>();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();

        async Task<string> TokenAsync(string role, string? institution)
        {
            var name = Harness.NewName();
            var password = Harness.Secret();
            await admin.CreateUserAsync(new NewUser(null, name, "T " + name, role, institution), password, "phase5-layer-test");
            var result = await identity.SignInAsync(name, password, new RequestContext());
            return result.Access!.Token;
        }

        var applicant = await TokenAsync(IdentityRoles.Applicant, null);
        var officer = await TokenAsync(IdentityRoles.Officer, "DEVELOPMENT_DS");

        var report = new List<string>();
        foreach (var (name, _) in Policies)
        {
            // anonymous
            var anon = await ProbeAsync(client, "/layer/" + name, null);
            report.Add($"{name}/anonymous: {(int)anon.Status} layer={anon.Layer}");
            Assert.Equal(HttpStatusCode.Unauthorized, anon.Status);
            Assert.Equal("policy", anon.Layer);

            // applicant
            var app1 = await ProbeAsync(client, "/layer/" + name, applicant);
            report.Add($"{name}/applicant: {(int)app1.Status} layer={app1.Layer}");

            // officer, no institution claim (no grant on the route case)
            var off = await ProbeAsync(client, "/layer/" + name, officer);
            report.Add($"{name}/officer-no-grant: {(int)off.Status} layer={off.Layer}");

            // officer with an institution claim (a grant on the route case)
            var granted = await ProbeAsync(client, "/layer/" + name, officer, "DEVELOPMENT_EXTERNAL");
            report.Add($"{name}/officer-with-grant: {(int)granted.Status} layer={granted.Layer}");

            foreach (var probe in new[] { app1, off, granted })
                Assert.Equal(probe.Status == HttpStatusCode.Forbidden ? "policy" : "handler", probe.Layer);
        }

        // the in-handler shape: the policy allows, the handler denies, so no policy marker is set
        var handler = await ProbeAsync(client, "/layer/HandlerDenies", applicant);
        report.Add($"HandlerDenies/applicant: {(int)handler.Status} layer={handler.Layer}");
        Assert.Equal(HttpStatusCode.Forbidden, handler.Status);
        Assert.Equal("handler", handler.Layer);

        // the per-policy verdict generalises because every action carries one of these four policies
        var actionPolicies = typeof(CasesController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract && t.IsPublic
                        && t.Namespace == typeof(CasesController).Namespace)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes().OfType<HttpMethodAttribute>().Any())
                .Select(m => m.GetCustomAttributes(true).OfType<IAuthorizeData>().Concat(
                    t.GetCustomAttributes(true).OfType<IAuthorizeData>()).Select(a => a.Policy).FirstOrDefault()))
            .ToList();
        Assert.All(actionPolicies, p => Assert.Contains(p, Policies.Select(x => x.Policy).Append(null)));

        foreach (var line in report) Console.WriteLine("LAYER " + line);
        await File.WriteAllLinesAsync(Path.Combine(Path.GetTempPath(), "phase5-authz-layers.txt"), report);
    }
}
