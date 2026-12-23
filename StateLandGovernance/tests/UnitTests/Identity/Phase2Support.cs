using System.Net;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.EntityFrameworkCore;
using StateLandGovernance.Api.Identity;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Services;
using StateLandGovernance.LandIntelligence.Presentation.Security;

namespace StateLandGovernance.UnitTests.Identity;

/// <summary>A pipeline shaped like Program.cs: real C1 JwtBearer, the identity hooks, the Standard middleware, authorization.</summary>
public sealed class PipelineHost : IAsyncDisposable
{
    public WebApplication App { get; }
    public FakeClock Clock { get; }
    public HttpClient Client { get; }
    public string SigningKeyBase64 { get; }

    private PipelineHost(WebApplication app, FakeClock clock, string key) { App = app; Clock = clock; SigningKeyBase64 = key; Client = app.GetTestClient(); }

    public static async Task<PipelineHost> StartAsync(IdentityMode mode, string connection, Dictionary<string, string?>? extra = null, int cacheSeconds = 30)
    {
        var key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)); // test-only random key
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        var settings = new Dictionary<string, string?>
        {
            ["Identity:Mode"] = mode.ToString(), ["ConnectionStrings:Identity"] = connection, ["Identity:SessionCacheSeconds"] = cacheSeconds.ToString(),
            ["LandIntelligence:Authentication:JwtSigningKeyBase64"] = key,
        };
        // the Api project's Development settings may leak into the test host: start from "all bypasses off"
        foreach (var flag in StandardModeHardening.BypassFlags) settings[flag] = "false";
        foreach (var kv in extra ?? new()) settings[kv.Key] = kv.Value;
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddLandIntelligenceAuthentication(builder.Configuration, builder.Environment);
        builder.Services.AddIdentityHost(builder.Configuration);
        var app = builder.Build();
        app.UseRouting();
        app.UseStandardIdentityHardening();
        app.UseAuthentication();
        app.UseStandardIdentityAuthenticationGuards();
        app.UseAuthorization();
        app.MapGet("/probe", (ClaimsPrincipal user) => Results.Ok(user.FindFirstValue(ClaimTypes.NameIdentifier))).RequireAuthorization();
        app.MapGet("/headers", (HttpContext c) => Results.Ok(new { role = c.Request.Headers.ContainsKey("X-Actor-Role"), id = c.Request.Headers.ContainsKey("X-Actor-Id"), lfw = c.Request.Headers.ContainsKey("X-Lease-File-Workspace-Actor") }));
        foreach (var path in new[] { "/api/auth/sign-in", "/api/auth/me", "/api/development-auth/screening-scenarios", "/api/v1/land/auth/session", "/api/identity-not-blocked" })
            app.MapGet(path, () => Results.Ok("reachable"));
        app.MapPost("/api/workflow-governance/ocr/demo", () => Results.Ok("reachable"));
        await app.StartAsync();
        return new PipelineHost(app, clock, key);
    }

    public LandIntelligenceJwtTokenService Tokens => App.Services.GetRequiredService<LandIntelligenceJwtTokenService>();

    public async Task<HttpStatusCode> GetAsync(string path, string? bearer = null, params (string, string)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (bearer != null) request.Headers.Authorization = new("Bearer", bearer);
        foreach (var (k, v) in headers) request.Headers.Add(k, v);
        using var response = await Client.SendAsync(request);
        return response.StatusCode;
    }

    /// <summary>A token exactly like the C1 demo-session / legacy dev sign-in would mint (no identity_session claim).</summary>
    public string C1DemoToken(Guid actor, string role = "Officer") => Tokens.CreateAccessToken(actor, [role]);

    public string LegacyDevToken(Guid actor, string role = "Officer")
    {
        var source = new JwtSecurityTokenHandler().ReadJwtToken(Tokens.CreateAccessToken(actor, [role]));
        var claims = source.Claims.Where(c => c.Type is not ("exp" or "nbf" or "iss" or "aud" or "jti")).ToList();
        claims.Add(new("development_account", "ds")); claims.Add(new("development_session", Guid.NewGuid().ToString("N")));
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(source.Issuer, source.Audiences.Single(), claims,
            DateTime.UtcNow, DateTime.UtcNow.AddHours(1), new SigningCredentials(Tokens.CreateValidationParameters().IssuerSigningKey, SecurityAlgorithms.HmacSha256)));
    }

    public async Task<(string Token, UserAccount User)> SignInNewUserAsync(Harness unused, string role = IdentityRoles.Officer, string? institution = "DS")
    {
        var password = Harness.Secret();
        await using var scope = App.Services.CreateAsyncScope();
        var name = Harness.NewName();
        await scope.ServiceProvider.GetRequiredService<IdentityAdministration>()
            .CreateUserAsync(new NewUser(null, name, "T " + name, role, role == IdentityRoles.Officer ? institution : null), password, "test");
        var result = await scope.ServiceProvider.GetRequiredService<IdentityService>().SignInAsync(name, password, new RequestContext());
        return (result.Access!.Token, result.User!);
    }

    public ValueTask DisposeAsync() { Client.Dispose(); return App.DisposeAsync(); }
}
