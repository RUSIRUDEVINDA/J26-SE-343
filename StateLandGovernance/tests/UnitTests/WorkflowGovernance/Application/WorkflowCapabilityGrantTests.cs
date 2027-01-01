namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.Authority;
using StateLandGovernance.WorkflowGovernance.Presentation.Security;

/// <summary>
/// Workflow unblock step 1. The responsible DS reviewer must be able to approve and activate the
/// plan it generated, so WorkflowPlanApprover and WorkflowExecutor belong to the intake grant.
/// Every fixture here is explicitly synthetic and is never inserted into a runtime database.
/// </summary>
public sealed class WorkflowCapabilityGrantTests
{
    private static readonly Guid Reviewer = Guid.NewGuid(), Case = Guid.NewGuid(), Document = Guid.NewGuid();
    private const string Office = "TEST_ONLY_DS";

    private sealed class FakeStore(Guid caseId, Guid document) : ICaseAssignmentStore
    {
        public CaseAssignmentState State = new(caseId, 0, null, null, null, null, "Unassigned", null, []);
        public Task<CaseAssignmentState?> ReadAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult<CaseAssignmentState?>(id == State.CaseId ? State : null);
        public Task<CaseAssignmentState> EnsureAsync(Guid id, CancellationToken ct = default) => Task.FromResult(State);
        public Task<bool> DocumentBelongsAsync(Guid id, Guid doc, CancellationToken ct = default) =>
            Task.FromResult(id == State.CaseId && doc == document);
        public Task<CaseAssignmentState> SaveAsync(CaseAssignmentState next, int revision, CancellationToken ct = default)
        { State = next; return Task.FromResult(next); }
        public Task<IReadOnlyList<IntakeCaseSummary>> ListAsync(Guid? a, Guid? r, string? o, bool u, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<IntakeCaseSummary>>([]);
        public Task<IReadOnlyList<IntakeJurisdictionPolicy>> PoliciesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<IntakeJurisdictionPolicy>>([]);
        public Task PublishPolicyAsync(IntakeJurisdictionPolicy p, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed record FakeDirectory(EligibleCaseReviewer? Direct) : IIntakeAssignmentDirectory
    {
        public IntakeCoordinatorScope? Coordinator(Guid actor) => null;
        public IReadOnlyList<EligibleCaseReviewer> Reviewers => Direct is null ? [] : [Direct];
        public EligibleCaseReviewer? DirectIntakeReviewer => Direct;
    }

    private static ClaimsPrincipal Principal(Guid actor, string role) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, actor.ToString("D")), new Claim(ClaimTypes.Role, role),
         new Claim("exp", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString())], "verified-test-token"));

    private static IHttpContextAccessor RouteTo(Guid caseId)
    {
        var context = new DefaultHttpContext();
        context.Request.RouteValues["caseId"] = caseId.ToString("D");
        return new HttpContextAccessor { HttpContext = context };
    }

    private static async Task<(FakeStore Store, CaseAssignmentState State)> AssignAsync()
    {
        var store = new FakeStore(Case, Document);
        var service = new CaseAssignmentService(store, new FakeDirectory(new(Reviewer, "TEST reviewer", Office)));
        var state = await service.AssignDirectAtIntakeAsync(Case, Document, default);
        return (store, state);
    }

    [Fact]
    public async Task DirectDsIntakeGrantCarriesPlanApprovalAndExecution()
    {
        var (_, state) = await AssignAsync();
        Assert.NotNull(state.Active);
        Assert.Contains("WorkflowPlanner", state.Active!.Capabilities);
        Assert.Contains("WorkflowPlanApprover", state.Active.Capabilities);
        Assert.Contains("WorkflowExecutor", state.Active.Capabilities);
        // The two additions stay separable: neither is a rename or an alias of an existing capability.
        Assert.Equal(state.Active.Capabilities.Length, state.Active.Capabilities.Distinct().Count());
        Assert.Equal("DirectDsIntake", state.RoutingState);
    }

    [Fact]
    public async Task GrantedCapabilitiesReachTheTokenForTheAssignedReviewer()
    {
        var (store, _) = await AssignAsync();
        var principal = await new WorkflowAssignmentClaimsTransformation(
            new ConfigurationBuilder().Build(), RouteTo(Case), store).TransformAsync(Principal(Reviewer, "Officer"));

        Assert.True(principal.HasClaim("authority_case_id", Case.ToString("D")));
        Assert.True(principal.HasClaim("capability", "WorkflowPlanApprover"));
        Assert.True(principal.HasClaim("capability", "WorkflowExecutor"));
        // The transformation intersects the grant with ProposalReviewCapabilities, so the token can
        // never carry a capability this array does not list.
        Assert.All(principal.FindAll("capability").Select(c => c.Value),
            value => Assert.Contains(value, CaseAssignmentService.ProposalReviewCapabilities));
    }

    [Fact]
    public async Task ApplicantAndOtherOfficersCarryNeitherCapability()
    {
        var (store, _) = await AssignAsync();
        var config = new ConfigurationBuilder().Build();

        foreach (var (actor, role) in new[] { (Guid.NewGuid(), "Applicant"), (Guid.NewGuid(), "Officer") })
        {
            var principal = await new WorkflowAssignmentClaimsTransformation(config, RouteTo(Case), store)
                .TransformAsync(Principal(actor, role));
            Assert.False(principal.HasClaim("capability", "WorkflowPlanApprover"));
            Assert.False(principal.HasClaim("capability", "WorkflowExecutor"));
            Assert.False(principal.HasClaim(c => c.Type == "authority_case_id"));
        }
    }

    [Fact]
    public async Task ExternalInstitutionGrantCarriesNeitherCapability()
    {
        var (store, _) = await AssignAsync();
        var external = Guid.NewGuid();
        // A configured institutional grant for a managed case: the external reviewer is not the active
        // assignee, so only the configured capabilities apply and planning authority is not among them.
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WorkflowGovernance:AuthorityAssignments:0:ActorId"] = external.ToString("D"),
            ["WorkflowGovernance:AuthorityAssignments:0:CaseId"] = Case.ToString("D"),
            ["WorkflowGovernance:AuthorityAssignments:0:InstitutionCode"] = "TEST_ONLY_EXTERNAL",
            ["WorkflowGovernance:AuthorityAssignments:0:SourceReference"] = "TEST-ONLY-external-grant",
            ["WorkflowGovernance:AuthorityAssignments:0:ExpiresAtUtc"] = DateTimeOffset.UtcNow.AddMinutes(10).ToString("O"),
            ["WorkflowGovernance:AuthorityAssignments:0:Capabilities:0"] = "InstitutionalReviewer",
        }).Build();

        var principal = await new WorkflowAssignmentClaimsTransformation(config, RouteTo(Case), store)
            .TransformAsync(Principal(external, "Officer"));

        Assert.True(principal.HasClaim("capability", "InstitutionalReviewer"));
        Assert.False(principal.HasClaim("capability", "WorkflowPlanApprover"));
        Assert.False(principal.HasClaim("capability", "WorkflowExecutor"));
    }

    [Theory]
    [InlineData("WorkflowPlanApprover")]
    [InlineData("WorkflowExecutor")]
    public async Task AuthorityCheckAllowsTheGrantedCapabilityAndDeniesWhenItIsAbsent(string capability)
    {
        var (_, state) = await AssignAsync();
        var now = DateTime.UtcNow;
        var scope = new AuthorityScope(AuthorityScopeKind.LeaseCase, Case.ToString("D"));

        // Exactly how the controller helpers build their context from the token's capability claims.
        var granted = new VerifiedAuthorityContext(Reviewer, state.Active!.Capabilities, "LeaseCase",
            Case.ToString("D"), now.AddSeconds(-1), now, now.AddHours(1));
        granted.ToDomain().EnsureAuthorizes(Reviewer, capability, scope, now);

        var withheld = granted with { Capabilities = state.Active.Capabilities.Where(c => c != capability).ToArray() };
        Assert.ThrowsAny<Exception>(() => withheld.ToDomain().EnsureAuthorizes(Reviewer, capability, scope, now));
    }
}
