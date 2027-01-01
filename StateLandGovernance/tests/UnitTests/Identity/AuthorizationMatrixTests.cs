using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StateLandGovernance.Api.Identity;
using StateLandGovernance.Identity.Services;
using StateLandGovernance.WorkflowGovernance.Presentation.Controllers;

namespace StateLandGovernance.UnitTests.Identity;

/// <summary>Phase 4: every WorkflowGovernance action must be behind an authorization attribute. A new action
/// added without one fails this test. Anonymous access needs an entry in <see cref="AllowAnonymousWithReason"/>.</summary>
public sealed class AuthorizationMatrixTests
{
    /// <summary>Intentionally empty: no WorkflowGovernance action is anonymous. Add "Controller.Action" => reason only
    /// with a documented reason (and [AllowAnonymous] on the action).</summary>
    private static readonly Dictionary<string, string> AllowAnonymousWithReason = new();

    private static readonly string[] KnownPolicies =
    [
        WorkflowPolicies.Authenticated, WorkflowPolicies.Officer, WorkflowPolicies.Institution, WorkflowPolicies.Applicant,
        WorkflowPolicies.AssignedOfficer,
    ];

    private static IEnumerable<(Type Controller, MethodInfo Action)> Actions() =>
        typeof(CasesController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract && t.IsPublic
                        && t.Namespace == typeof(CasesController).Namespace)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes().OfType<HttpMethodAttribute>().Any())
                .Select(m => (t, m)));

    private static IReadOnlyList<IAuthorizeData> AuthData(Type c, MethodInfo m) =>
        m.GetCustomAttributes(true).OfType<IAuthorizeData>().Concat(c.GetCustomAttributes(true).OfType<IAuthorizeData>()).ToList();

    [Fact]
    public void There_are_actions_to_check()
    {
        var all = Actions().ToList();
        Assert.True(all.Count >= 70, $"expected the 76 known actions, found {all.Count}");
    }

    [Fact]
    public void Every_action_has_authorization_or_a_documented_anonymous_entry()
    {
        var missing = new List<string>();
        foreach (var (c, m) in Actions())
        {
            var key = $"{c.Name}.{m.Name}";
            var anonymous = m.GetCustomAttributes(true).OfType<IAllowAnonymous>().Any();
            if (anonymous)
            {
                if (!AllowAnonymousWithReason.ContainsKey(key)) missing.Add($"{key}: [AllowAnonymous] without a documented reason");
                continue;
            }
            if (AuthData(c, m).Count == 0) missing.Add($"{key}: no [Authorize] on the action or the controller");
        }
        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void Controllers_have_a_class_level_baseline_so_new_actions_are_protected_by_default()
    {
        foreach (var c in Actions().Select(a => a.Controller).Distinct())
            Assert.True(c.GetCustomAttributes(true).OfType<IAuthorizeData>().Any(), $"{c.Name} has no class-level [Authorize]");
    }

    [Fact]
    public void Every_referenced_policy_is_a_registered_workflow_policy()
    {
        foreach (var (c, m) in Actions())
            foreach (var d in AuthData(c, m).Where(d => !string.IsNullOrEmpty(d.Policy)))
                Assert.Contains(d.Policy!, KnownPolicies);
    }

    [Fact]
    public void Policy_usage_snapshot_matches_the_reviewed_matrix()
    {
        // Reviewed in phase 4 (see AUTHZ_GAP.md / AUTH_DESIGN.md). Changing it must be a conscious act.
        var counts = Actions().Where(a => a.Controller == typeof(CasesController))
            .GroupBy(a => a.Action.GetCustomAttributes(true).OfType<AuthorizeAttribute>().FirstOrDefault()?.Policy ?? "(class baseline)")
            .ToDictionary(g => g.Key, g => g.Count());
        // 39 = 38 + the add-institution endpoint (reviewed 2026-12-23): POST .../workflow-plan/add-institution, officer policy, and the
        // handler requires the case-scoped WorkflowPlanner capability exactly like generate and approve.
        // 40 = 39 + the Commissioner-review release endpoint (reviewed 2026-12-28, development assumption pending owner confirmation):
        // POST .../workflow-execution/commissioner-review/release, officer policy, and the handler requires the case-scoped CommissionerReviewer
        // capability, so a decision-maker cannot release their own referral without that capability.
        Assert.Equal(40, counts[WorkflowPolicies.Officer]);
        // 21 = 18 + the DS suggestions endpoint + the institution inbox and institution documents endpoints (reviewed 2026-12-23;
        // each is read-only, handler-checked against the caller's own institution claim).
        Assert.Equal(21, counts[WorkflowPolicies.Institution]);
        Assert.Equal(2, counts[WorkflowPolicies.Applicant]);
        Assert.Equal(12, counts["(class baseline)"]);
    }

    [Fact]
    public void Parcel_link_endpoints_are_all_behind_the_assigned_officer_policy()
    {
        var actions = Actions().Where(a => a.Controller == typeof(CaseParcelLinkController)).ToList();
        Assert.Equal(4, actions.Count);   // GET, PUT, DELETE and POST not-covered (added 2026-12-28)
        foreach (var (c, m) in actions)
            Assert.Contains(AuthData(c, m), d => d.Policy == WorkflowPolicies.AssignedOfficer);
    }

    [Fact]
    public void Extent_acknowledgement_is_behind_the_assigned_officer_policy()
    {
        // Reviewed 2026-12-28: POST .../screening/extent-acknowledgement lives in its own controller with the same AssignedOfficer policy as
        // the parcel link, and the handler checks the assignment to the case (not any officer). Development assumption, pending owner confirmation.
        var actions = Actions().Where(a => a.Controller == typeof(CaseExtentAcknowledgementController)).ToList();
        Assert.Single(actions);
        foreach (var (c, m) in actions)
            Assert.Contains(AuthData(c, m), d => d.Policy == WorkflowPolicies.AssignedOfficer);
    }

    // ---- policy semantics -------------------------------------------------------------------------------------
    private static IAuthorizationService Service(IdentityMode mode)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<IOptions<IdentityOptions>>(Options.Create(new IdentityOptions { Mode = mode }));
        services.AddWorkflowGovernancePolicies();
        return services.BuildServiceProvider().GetRequiredService<IAuthorizationService>();
    }

    private static ClaimsPrincipal User(string? role, string? institution = null, bool authenticated = true)
    {
        var claims = new List<Claim>();
        if (role != null) claims.Add(new Claim(ClaimTypes.Role, role));
        if (institution != null) claims.Add(new Claim("institution", institution));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "test" : null));
    }

    [Theory]
    // policy, principal, expected in Standard
    [InlineData(WorkflowPolicies.Authenticated, "anonymous", false)]
    [InlineData(WorkflowPolicies.Authenticated, "applicant", true)]
    [InlineData(WorkflowPolicies.Authenticated, "officer", true)]
    [InlineData(WorkflowPolicies.Officer, "anonymous", false)]
    [InlineData(WorkflowPolicies.Officer, "applicant", false)]
    [InlineData(WorkflowPolicies.Officer, "officer", true)]
    [InlineData(WorkflowPolicies.Officer, "institution-officer", true)]
    [InlineData(WorkflowPolicies.Institution, "anonymous", false)]
    [InlineData(WorkflowPolicies.Institution, "applicant", false)]
    [InlineData(WorkflowPolicies.Institution, "officer", false)]
    [InlineData(WorkflowPolicies.Institution, "institution-officer", true)]
    [InlineData(WorkflowPolicies.Applicant, "anonymous", false)]
    [InlineData(WorkflowPolicies.Applicant, "applicant", true)]
    [InlineData(WorkflowPolicies.Applicant, "officer", false)]
    // AssignedOfficer (parcel link, 2026-12-26): officer roles only. The assignment to the case is checked in CaseParcelLinkService.
    [InlineData(WorkflowPolicies.AssignedOfficer, "anonymous", false)]
    [InlineData(WorkflowPolicies.AssignedOfficer, "applicant", false)]
    [InlineData(WorkflowPolicies.AssignedOfficer, "officer", true)]
    [InlineData(WorkflowPolicies.AssignedOfficer, "institution-officer", true)]
    public async Task Standard_mode_policy_decisions(string policy, string who, bool expected)
    {
        var user = who switch
        {
            "anonymous" => User(null, authenticated: false),
            "applicant" => User("Applicant"),
            "officer" => User("Officer"),
            _ => User("Officer", "DS"),
        };
        var result = await Service(IdentityMode.Standard).AuthorizeAsync(user, null, policy);
        Assert.Equal(expected, result.Succeeded);
    }

    [Theory]
    [InlineData(IdentityMode.Legacy)]
    [InlineData(IdentityMode.Dual)]
    public async Task Legacy_and_dual_policies_do_not_change_existing_behaviour(IdentityMode mode)
    {
        // Even anonymous callers pass the policy, so the Development X-Actor-* loopback fallback and the in-handler checks
        // behave exactly as before. The in-handler checks still return their own 403.
        foreach (var policy in KnownPolicies)
            Assert.True((await Service(mode).AuthorizeAsync(User(null, authenticated: false), null, policy)).Succeeded, policy);
    }
}