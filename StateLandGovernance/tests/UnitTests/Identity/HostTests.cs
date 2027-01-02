using System.IdentityModel.Tokens.Jwt;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using StateLandGovernance.Api.Identity;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Services;
using StateLandGovernance.LandIntelligence.Application.Configuration;
using StateLandGovernance.LandIntelligence.Presentation.Security;

namespace StateLandGovernance.UnitTests.Identity;

public sealed class HostTests
{
    private static async Task<WebApplication> StartAsync(Dictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddControllers().AddApplicationPart(typeof(IdentityController).Assembly);
        // mirrors Program.cs: the existing global policy has no credentials
        builder.Services.AddCors(o => o.AddPolicy("DevelopmentFrontend", p => p.WithOrigins("http://localhost:3000").AllowAnyHeader().AllowAnyMethod()));
        // the real host gets these from C1's own registration (AddLandIntelligenceAuthentication); the key is random and test-only
        builder.Services.Configure<LandIntelligenceAuthenticationOptions>(o =>
            o.JwtSigningKeyBase64 = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)));
        builder.Services.AddSingleton<LandIntelligenceJwtTokenService>();
        builder.Services.AddIdentityHost(builder.Configuration);
        var app = builder.Build();
        app.UseRouting();
        app.UseCors("DevelopmentFrontend");
        app.MapControllers();
        app.MapGet("/api/other", () => "ok");
        await app.StartAsync();
        return app;
    }

    private static Dictionary<string, string?> Dual() => new()
    {
        ["Identity:Mode"] = "Dual", ["ConnectionStrings:Identity"] = "Host=localhost;Database=never_connected;Username=x;Password=x",
    };

    [Fact]
    public async Task LegacyMode_IdentityRoutesAre404_AndNothingIsRegistered()
    {
        await using var app = await StartAsync(new() { ["Identity:Mode"] = "Legacy" });
        var client = app.GetTestClient();
        foreach (var path in new[] { "/api/identity/status", "/api/identity/me" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/identity/sign-in", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"))).StatusCode);
        Assert.Null(app.Services.GetService<IdentityService>());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/other")).StatusCode);
    }

    [Fact]
    public async Task DefaultModeWhenUnset_IsLegacy()
    {
        // appsettings.json now sets a mode, so remove it here to test the built-in default.
        await using var app = await StartAsync(new() { ["Identity:Mode"] = null });
        Assert.Equal(HttpStatusCode.NotFound, (await app.GetTestClient().GetAsync("/api/identity/status")).StatusCode);
    }

    [Fact]
    public async Task DualMode_StatusIsServed()
    {
        await using var app = await StartAsync(Dual());
        var response = await app.GetTestClient().GetAsync("/api/identity/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Dual", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Cors_CredentialsOnlyForIdentityRoutes_AndOnlyForTheExactOrigin()
    {
        await using var app = await StartAsync(Dual());
        var client = app.GetTestClient();
        HttpRequestMessage Preflight(string path, string origin)
        {
            var r = new HttpRequestMessage(HttpMethod.Options, path);
            r.Headers.Add("Origin", origin); r.Headers.Add("Access-Control-Request-Method", "POST");
            r.Headers.Add("Access-Control-Request-Headers", "content-type,x-requested-with");
            return r;
        }
        var ok = await client.SendAsync(Preflight("/api/identity/refresh", "http://localhost:3000"));
        Assert.Equal("true", ok.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        Assert.Equal("http://localhost:3000", ok.Headers.GetValues("Access-Control-Allow-Origin").Single());
        var evil = await client.SendAsync(Preflight("/api/identity/refresh", "http://evil.example"));
        Assert.False(evil.Headers.Contains("Access-Control-Allow-Origin"));
        var loopback = await client.SendAsync(Preflight("/api/identity/refresh", "http://127.0.0.1:3000"));
        Assert.False(loopback.Headers.Contains("Access-Control-Allow-Origin"));
        var other = await client.SendAsync(Preflight("/api/other", "http://localhost:3000"));
        Assert.False(other.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("http://localhost:3000/")]
    [InlineData("localhost:3000")]
    public async Task Wildcard_OrMalformedOrigins_AreRejectedAtStartup(string origin)
    {
        var settings = Dual(); settings["Identity:AllowedOrigins:0"] = origin;
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => StartAsync(settings));
    }

    [Fact]
    public async Task Refresh_RequiresTheCustomHeader_BeforeTouchingTheDatabase()
    {
        await using var app = await StartAsync(Dual());
        var response = await app.GetTestClient().PostAsync("/api/identity/refresh", null);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public void AccessToken_IsFifteenMinutes_CarriesIdentityOnly_AndValidatesWithTheSharedParameters()
    {
        var key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)); // test-only random key
        var authOptions = Microsoft.Extensions.Options.Options.Create(new LandIntelligenceAuthenticationOptions { JwtSigningKeyBase64 = key });
        var tokens = new LandIntelligenceJwtTokenService(authOptions);
        var issuer = new LandIntelligenceAccessTokenIssuer(tokens, Microsoft.Extensions.Options.Options.Create(new IdentityOptions()));
        var user = new UserAccount { Id = Guid.NewGuid(), Role = IdentityRoles.Officer, Username = "x", InstitutionCode = "DS" };
        var family = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var access = issuer.Issue(user, family, now, TimeSpan.FromMinutes(15));

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(access.Token);
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.ValidFrom);
        Assert.Equal(family.ToString("D"), jwt.Claims.Single(c => c.Type == "identity_session").Value);
        Assert.Equal(user.Id.ToString("D"), jwt.Claims.Single(c => c.Type == "sub").Value);
        Assert.Equal(user.Id.ToString("D"), jwt.Claims.Single(c => c.Type == "land_intelligence_owner_id").Value);
        Assert.Equal(["Officer"], jwt.Claims.Where(c => c.Type is "role" or System.Security.Claims.ClaimTypes.Role).Select(c => c.Value));
        Assert.DoesNotContain(jwt.Claims, c => c.Type is "capability" or "institution" or "development_account" || c.Type.StartsWith("authority_"));
        // accepted by the very same validation parameters the API's JwtBearer uses
        new JwtSecurityTokenHandler().ValidateToken(access.Token, tokens.CreateValidationParameters(), out var validated);
        Assert.NotNull(validated);
    }

    [Fact]
    public void LandIntelligenceRoles_AreOptIn()
    {
        var key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
        var tokens = new LandIntelligenceJwtTokenService(Microsoft.Extensions.Options.Options.Create(new LandIntelligenceAuthenticationOptions { JwtSigningKeyBase64 = key }));
        var issuer = new LandIntelligenceAccessTokenIssuer(tokens, Microsoft.Extensions.Options.Options.Create(new IdentityOptions { IssueLandIntelligenceRoles = true }));
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(issuer.Issue(new UserAccount { Id = Guid.NewGuid(), Role = IdentityRoles.Applicant }, Guid.NewGuid(), DateTimeOffset.UtcNow, TimeSpan.FromMinutes(15)).Token);
        Assert.Equal(new[] { "Applicant", "land_intelligence_applicant" }, jwt.Claims.Where(c => c.Type is "role" or System.Security.Claims.ClaimTypes.Role).Select(c => c.Value).Order());
    }
}
