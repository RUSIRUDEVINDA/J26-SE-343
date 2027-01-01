using Xunit;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using StateLandGovernance.Api.Security;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Presentation.Security;

namespace StateLandGovernance.UnitTests.Api;

/// <summary>
/// The local sign-in token carries identity only, so the institution inbox (no case in its route) had no institution to read.
/// C3's claims transformation now adds the account's own institution, but only in Development with LocalDevelopmentSignIn:Enabled,
/// only for an account that exists and belongs to this actor, only away from case routes, and never over an existing claim.
/// Profiles are read for institution and actor id only; no password or hash is touched.
/// </summary>
public sealed class DevelopmentInstitutionClaimTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IReadOnlyList<Dictionary<string, string>> Profiles() => DemoAccountProfiles.Create().Select(p => new Dictionary<string, string>
    {
        ["Username"] = p["Username"], ["ActorId"] = p["ActorId"], ["Institution"] = p.TryGetValue("Institution", out var i) ? i : "",
    }).ToList();

    public static IEnumerable<object[]> AccountNames() => DemoAccountProfiles.Create().Select(p => new object[] { p["Username"] });

    private static IConfiguration Config(bool? flag = true, IEnumerable<Dictionary<string, string>>? profiles = null)
    {
        var values = new Dictionary<string, string?>();
        if (flag is not null) values["LocalDevelopmentSignIn:Enabled"] = flag.Value.ToString();
        var index = 0;
        foreach (var profile in profiles ?? Profiles())
        {
            foreach (var (key, value) in profile) values[$"LocalDevelopmentSignIn:Accounts:{index}:{key}"] = value;
            index++;
        }
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static ClaimsPrincipal Principal(string actor, string? account, params Claim[] extra)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, actor), new(ClaimTypes.Role, "Officer"),
            new("exp", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString()),
        };
        if (account is not null) claims.Add(new("development_account", account));
        claims.AddRange(extra);
        return new(new ClaimsIdentity(claims, "verified-test-token"));
    }

    private static WorkflowAssignmentClaimsTransformation Transformer(IConfiguration config, string environment = "Development", IHttpContextAccessor? accessor = null) =>
        new(config, accessor, null, new Env(environment));

    private static string[] Institutions(ClaimsPrincipal principal) => principal.FindAll("institution").Select(c => c.Value).ToArray();

    [Theory]
    [MemberData(nameof(AccountNames))]
    public async Task EveryDemoAccount_GetsItsOwnInstitution_InDevelopmentWithTheFlagOn(string username)
    {
        var profile = Profiles().Single(p => p["Username"] == username);
        var principal = await Transformer(Config()).TransformAsync(Principal(profile["ActorId"], username));
        if (string.IsNullOrWhiteSpace(profile["Institution"])) Assert.Empty(Institutions(principal));
        else Assert.Equal([profile["Institution"]], Institutions(principal));
    }

    [Theory]
    [InlineData("ds", "DS")]
    [InlineData("commissioner", "LCGD")]
    [InlineData("survey", "SURVEY_DEPARTMENT")]
    [InlineData("valuation", "VALUATION_DEPARTMENT")]
    [InlineData("ministry", "MINISTRY_OF_LANDS")]
    [InlineData("minister", "MINISTER_OF_LANDS")]
    [InlineData("cabinet", "CABINET_OF_MINISTERS")]
    [InlineData("provincial", "PROVINCIAL_LC")]
    [InlineData("interprovincial", "INTER_PROVINCIAL_LC")]
    public async Task TheClaimMatchesTheStageCodeThroughTheAliasMap(string username, string stageCode)
    {
        var profile = Profiles().Single(p => p["Username"] == username);
        var principal = await Transformer(Config()).TransformAsync(Principal(profile["ActorId"], username));
        // The claim keeps the account's own name (CasesController compares it to "COMMISSIONER"); matching resolves the alias.
        Assert.True(InstitutionAliases.Same(Institutions(principal).Single(), stageCode));
    }

    [Fact]
    public async Task TheCommissionerClaimKeepsItsOwnNameSoExistingExactChecksStillWork()
    {
        var profile = Profiles().Single(p => p["Username"] == "commissioner");
        var principal = await Transformer(Config()).TransformAsync(Principal(profile["ActorId"], "commissioner"));
        Assert.Equal(["COMMISSIONER"], Institutions(principal));
        Assert.Equal("LCGD", InstitutionAliases.Canonical(Institutions(principal).Single()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task WithTheFlagOffOrMissing_NoInstitutionIsAdded(bool? flag)
    {
        var ds = Profiles().Single(p => p["Username"] == "ds");
        Assert.Empty(Institutions(await Transformer(Config(flag)).TransformAsync(Principal(ds["ActorId"], "ds"))));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("")]
    public async Task OutsideDevelopment_NoInstitutionIsAdded_EvenWithTheFlagOn(string environment)
    {
        var ds = Profiles().Single(p => p["Username"] == "ds");
        Assert.Empty(Institutions(await Transformer(Config(), environment).TransformAsync(Principal(ds["ActorId"], "ds"))));
    }

    [Fact]
    public async Task WithoutAHostEnvironment_NothingIsAdded()
    {
        var ds = Profiles().Single(p => p["Username"] == "ds");
        var principal = await new WorkflowAssignmentClaimsTransformation(Config()).TransformAsync(Principal(ds["ActorId"], "ds"));
        Assert.Empty(Institutions(principal));
    }

    [Fact]
    public async Task AnExistingInstitutionClaimIsKept_AndNothingIsAddedBesideIt()
    {
        var ds = Profiles().Single(p => p["Username"] == "ds");
        var principal = await Transformer(Config()).TransformAsync(Principal(ds["ActorId"], "ds", new Claim("institution", "SOMETHING_ELSE")));
        Assert.Equal(["SOMETHING_ELSE"], Institutions(principal));
    }

    [Fact]
    public async Task RunningTheTransformationTwice_DoesNotDuplicateTheClaim()
    {
        var ds = Profiles().Single(p => p["Username"] == "ds");
        var transformer = Transformer(Config());
        var principal = await transformer.TransformAsync(Principal(ds["ActorId"], "ds"));
        principal = await transformer.TransformAsync(principal);
        Assert.Single(Institutions(principal));
    }

    [Fact]
    public async Task AnUnknownAccount_AnActorMismatch_OrNoAccountClaim_GetsNothing()
    {
        var ds = Profiles().Single(p => p["Username"] == "ds");
        var survey = Profiles().Single(p => p["Username"] == "survey");
        var transformer = Transformer(Config());
        Assert.Empty(Institutions(await transformer.TransformAsync(Principal(ds["ActorId"], "nobody"))));
        Assert.Empty(Institutions(await transformer.TransformAsync(Principal(survey["ActorId"], "ds"))));          // another account's name, wrong actor
        Assert.Empty(Institutions(await transformer.TransformAsync(Principal(ds["ActorId"], null))));              // a token with no development_account claim
        Assert.Empty(Institutions(await transformer.TransformAsync(Principal(Guid.NewGuid().ToString(), "ds"))));
    }

    [Fact]
    public async Task AnAccountWithNoInstitution_GetsNothing()
    {
        var actor = Guid.NewGuid().ToString();
        var config = Config(true, [new() { ["Username"] = "blank", ["ActorId"] = actor, ["Institution"] = "  " }]);
        Assert.Empty(Institutions(await Transformer(config).TransformAsync(Principal(actor, "blank"))));
    }

    [Fact]
    public async Task CaseRouteRequests_AreUntouched()
    {
        var ds = Profiles().Single(p => p["Username"] == "ds");
        var http = new DefaultHttpContext();
        http.Request.RouteValues["caseId"] = Guid.NewGuid().ToString("D");
        var principal = await Transformer(Config(), accessor: new HttpContextAccessor { HttpContext = http }).TransformAsync(Principal(ds["ActorId"], "ds"));
        // On a case route an institution claim would change workspace access, so only the case assignment may supply it.
        Assert.Empty(Institutions(principal));
    }

    [Fact]
    public async Task ATokenWithoutTheDevelopmentAccountClaim_SuchAsAStandardModeToken_IsUnaffected()
    {
        var ds = Profiles().Single(p => p["Username"] == "ds");
        var principal = await Transformer(Config()).TransformAsync(Principal(ds["ActorId"], null));
        Assert.Empty(Institutions(principal));
        Assert.False(principal.HasClaim(c => c.Type == "capability"));
    }

    [Fact]
    public async Task TheAddedClaimGrantsNoCapabilityAndDoesNotChangeTheExpiry()
    {
        var ds = Profiles().Single(p => p["Username"] == "ds");
        var source = Principal(ds["ActorId"], "ds");
        var expiry = source.FindFirst("exp")!.Value;
        var principal = await Transformer(Config()).TransformAsync(source);
        Assert.False(principal.HasClaim(c => c.Type is "capability" or "authority_case_id"));
        Assert.Equal(expiry, principal.FindFirst("exp")!.Value);
    }
}
