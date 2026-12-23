using System.Net;
using Npgsql;
using StateLandGovernance.Api.Identity;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Services;
using Microsoft.Extensions.DependencyInjection;

namespace StateLandGovernance.UnitTests.Identity;

public sealed class StandardModeTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private static readonly Guid SomeActor = Guid.NewGuid();
    private Harness H => new(fixture);

    // ---- rejections -------------------------------------------------------------------------------------------

    [RequiresPostgresFact]
    public async Task Standard_StripsSpoofableActorHeaders_WhereDualLeavesThem()
    {
        await using var dual = await PipelineHost.StartAsync(IdentityMode.Dual, fixture.ConnectionString);
        await using var std = await PipelineHost.StartAsync(IdentityMode.Standard, fixture.ConnectionString);
        var headers = new[] { ("X-Actor-Role", "Officer"), ("X-Actor-Id", SomeActor.ToString()), ("X-Lease-File-Workspace-Actor", "someone") };
        using (var r = new HttpRequestMessage(HttpMethod.Get, "/headers")) { foreach (var (k, v) in headers) r.Headers.Add(k, v);
            Assert.Contains("\"role\":true", await (await dual.Client.SendAsync(r)).Content.ReadAsStringAsync()); }
        using (var r = new HttpRequestMessage(HttpMethod.Get, "/headers")) { foreach (var (k, v) in headers) r.Headers.Add(k, v);
            Assert.Equal("{\"role\":false,\"id\":false,\"lfw\":false}", await (await std.Client.SendAsync(r)).Content.ReadAsStringAsync()); }
    }

    [RequiresPostgresFact]
    public async Task Standard_ActorHeadersCannotAuthenticate_AnAuthorizedEndpoint()
    {
        await using var std = await PipelineHost.StartAsync(IdentityMode.Standard, fixture.ConnectionString);
        Assert.Equal(HttpStatusCode.Unauthorized, await std.GetAsync("/probe", null, ("X-Actor-Role", "Officer"), ("X-Actor-Id", SomeActor.ToString())));
    }

    [RequiresPostgresFact]
    public async Task Standard_BlocksDevelopmentSignInRoutesAndDemoSessionMint_With401AndNoBody()
    {
        await using var std = await PipelineHost.StartAsync(IdentityMode.Standard, fixture.ConnectionString);
        await using var dual = await PipelineHost.StartAsync(IdentityMode.Dual, fixture.ConnectionString);
        foreach (var path in new[] { "/api/auth/sign-in", "/api/auth/me", "/api/development-auth/screening-scenarios", "/api/v1/land/auth/session" })
        {
            using var blocked = await std.Client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, blocked.StatusCode);
            Assert.Equal("", await blocked.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.OK, (await dual.Client.GetAsync(path)).StatusCode); // Dual keeps the old routes
        }
        Assert.Equal(HttpStatusCode.OK, (await std.Client.GetAsync("/api/identity-not-blocked")).StatusCode); // prefix match is by segment
    }

    [RequiresPostgresFact]
    public async Task Standard_RejectsC1DemoTokensAndLegacyDevSessionTokens_DualAcceptsThem()
    {
        await using var std = await PipelineHost.StartAsync(IdentityMode.Standard, fixture.ConnectionString);
        await using var dual = await PipelineHost.StartAsync(IdentityMode.Dual, fixture.ConnectionString);
        foreach (var (host, expected) in new[] { (std, HttpStatusCode.Unauthorized), (dual, HttpStatusCode.OK) })
        {
            Assert.Equal(expected, await host.GetAsync("/probe", host.C1DemoToken(SomeActor)));
            Assert.Equal(expected, await host.GetAsync("/probe", host.LegacyDevToken(SomeActor)));
        }
    }

    [RequiresPostgresFact]
    public async Task IdentityToken_IsAcceptedInDualAndStandard_AndForgedScopeClaimsAreRefused()
    {
        foreach (var mode in new[] { IdentityMode.Dual, IdentityMode.Standard })
        {
            await using var host = await PipelineHost.StartAsync(mode, fixture.ConnectionString);
            var (token, user) = await host.SignInNewUserAsync(H);
            Assert.Equal(HttpStatusCode.OK, await host.GetAsync("/probe", token));
            // a token that carries a scope claim next to identity_session is a forgery attempt
            var forged = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(token);
            var claims = forged.Claims.Where(c => c.Type is not ("exp" or "nbf" or "iss" or "aud")).Append(new("capability", "CaseWorkspaceReviewer")).ToList();
            var bad = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
                forged.Issuer, forged.Audiences.Single(), claims, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5),
                new Microsoft.IdentityModel.Tokens.SigningCredentials(host.Tokens.CreateValidationParameters().IssuerSigningKey, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)));
            Assert.Equal(HttpStatusCode.Unauthorized, await host.GetAsync("/probe", bad));
        }
    }

    [RequiresPostgresFact]
    public async Task Standard_OcrDemoNeedsASignedInUser_DualLeavesItAsItWas()
    {
        await using var std = await PipelineHost.StartAsync(IdentityMode.Standard, fixture.ConnectionString);
        await using var dual = await PipelineHost.StartAsync(IdentityMode.Dual, fixture.ConnectionString);
        using (var anonymous = await std.Client.PostAsync("/api/workflow-governance/ocr/demo", new StringContent("{}")))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        var (token, _) = await std.SignInNewUserAsync(H);
        using (var request = new HttpRequestMessage(HttpMethod.Post, "/api/workflow-governance/ocr/demo") { Content = new StringContent("{}") })
        {
            request.Headers.Authorization = new("Bearer", token);
            using var signedIn = await std.Client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        }
        using var dualAnonymous = await dual.Client.PostAsync("/api/workflow-governance/ocr/demo", new StringContent("{}"));
        Assert.Equal(HttpStatusCode.OK, dualAnonymous.StatusCode);
    }

    // ---- enabled / revoked check and its cache window -----------------------------------------------------------

    [RequiresPostgresFact]
    public async Task SignOutAndDisable_TakeEffectImmediately_InTheSameProcess()
    {
        await using var host = await PipelineHost.StartAsync(IdentityMode.Standard, fixture.ConnectionString, cacheSeconds: 30);
        var (token, user) = await host.SignInNewUserAsync(H);
        Assert.Equal(HttpStatusCode.OK, await host.GetAsync("/probe", token)); // fills the cache
        await using (var scope = host.App.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IdentityAdministration>().SetActiveAsync(user.Username, false, "test");
        Assert.Equal(HttpStatusCode.Unauthorized, await host.GetAsync("/probe", token));

        var (token2, user2) = await host.SignInNewUserAsync(H);
        Assert.Equal(HttpStatusCode.OK, await host.GetAsync("/probe", token2));
        var family = System.Guid.Parse(new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(token2).Claims.Single(c => c.Type == "identity_session").Value);
        await using (var scope = host.App.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IdentityService>().SignOutAsync(family, user2.Id, new RequestContext());
        Assert.Equal(HttpStatusCode.Unauthorized, await host.GetAsync("/probe", token2));
    }

    [RequiresPostgresFact]
    public async Task ChangeMadeByAnotherProcess_IsSeenWithinTheThirtySecondCacheWindow_NotBefore()
    {
        await using var host = await PipelineHost.StartAsync(IdentityMode.Standard, fixture.ConnectionString, cacheSeconds: 30);
        var (token, user) = await host.SignInNewUserAsync(H);
        Assert.Equal(HttpStatusCode.OK, await host.GetAsync("/probe", token));
        // simulate the CLI (another process) disabling the account: raw SQL, no in-process invalidation
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("update auth.users set status = 'disabled' where id = @id", conn);
            cmd.Parameters.AddWithValue("id", user.Id);
            await cmd.ExecuteNonQueryAsync();
        }
        host.Clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal(HttpStatusCode.OK, await host.GetAsync("/probe", token));           // still inside the 30 s window
        host.Clock.Advance(TimeSpan.FromSeconds(11));
        Assert.Equal(HttpStatusCode.Unauthorized, await host.GetAsync("/probe", token)); // window over: re-checked
    }

    // ---- startup refusal ----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("LocalDevelopmentSignIn:Enabled")]
    [InlineData("PortalAuthentication:Enabled")]
    [InlineData("LandIntelligence:Authentication:AllowDemoOwnerHeader")]
    [InlineData("LandIntelligence:Authentication:AllowDevelopmentSessionEndpoint")]
    public async Task Standard_RefusesToStart_WhenABypassFlagIsOn_WithAClearMessage(string flag)
    {
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PipelineHost.StartAsync(IdentityMode.Standard, "Host=localhost;Database=never_connected", new() { [flag] = "true" }));
        Assert.Contains(flag, e.Message);
        Assert.Contains("Identity:Mode=Standard", e.Message);
        Assert.Contains("Dual or Legacy", e.Message);
    }

    [Theory]
    [InlineData("Dual")]
    [InlineData("Legacy")]
    public async Task DualAndLegacy_StartWithBypassFlagsOn(string mode)
    {
        await using var host = await PipelineHost.StartAsync(Enum.Parse<IdentityMode>(mode), "Host=localhost;Database=never_connected",
            new() { ["LocalDevelopmentSignIn:Enabled"] = "true", ["LandIntelligence:Authentication:AllowDemoOwnerHeader"] = "true" });
        Assert.NotNull(host.App);
    }

    [Fact]
    public async Task Standard_StartsWhenNoBypassFlagIsOn()
    {
        await using var host = await PipelineHost.StartAsync(IdentityMode.Standard, "Host=localhost;Database=never_connected");
        Assert.Equal(HttpStatusCode.Unauthorized, await host.GetAsync("/probe"));
    }

    [Fact]
    public void BypassFlagList_CoversEveryDevelopmentLoginSwitchTheHostReads() =>
        Assert.Equal(new[] { "LocalDevelopmentSignIn:Enabled", "PortalAuthentication:Enabled",
            "LandIntelligence:Authentication:AllowDemoOwnerHeader", "LandIntelligence:Authentication:AllowDevelopmentSessionEndpoint" },
            StandardModeHardening.BypassFlags);
}
