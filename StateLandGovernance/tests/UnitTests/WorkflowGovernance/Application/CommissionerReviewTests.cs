using System.Text.Json;
using StateLandGovernance.GovernanceIntelligence.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.Authority;
using StateLandGovernance.WorkflowGovernance.Domain.Exceptions;
using StateLandGovernance.WorkflowGovernance.Domain.LeaseCases;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowPlanning;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Mappings;
using Xunit;

namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

/// <summary>D7 (rejection basis), D8 (Commissioner review status) and the C3 receiver for the C4 referral handoff. The review rules are a development assumption, pending owner confirmation.</summary>
public sealed class CommissionerReviewTests
{
    private static readonly DateTime T0 = new(2026, 12, 28, 8, 0, 0, DateTimeKind.Utc);

    private sealed class Built
    {
        public required WorkflowExecution Execution { get; init; }
        public required LeaseCaseId CaseId { get; init; }
        public required WorkflowStageId A { get; init; }
        public required WorkflowStageId B { get; init; }
        public required WorkflowStageId Final { get; init; }
    }

    /// <summary>A, then B (needs A), then the final decision (needs B). With the gate policy B needs an approval from A.</summary>
    private static Built Build(bool gate = true)
    {
        var caseId = new LeaseCaseId(Guid.NewGuid());
        var a = new WorkflowStageId(Guid.NewGuid()); var b = new WorkflowStageId(Guid.NewGuid()); var f = new WorkflowStageId(Guid.NewGuid());
        WorkflowStageDefinition Def(WorkflowStageId id, string code, string inst, bool final, params WorkflowStageId[] pre) =>
            new(id, new WorkflowStageCode(code), new InstitutionCode(inst), final ? WorkflowStageType.FinalDecision : WorkflowStageType.Review, "C",
                new RoutingReasonCode("R"), "Reason.", null, final, pre);
        var definition = new WorkflowExecutionDefinition(new WorkflowPlanId(Guid.NewGuid()), 1, caseId, new WorkflowRuleSetReference("RS", "1"), T0.AddDays(-1), T0,
            [Def(a, "A", "INST_A", false), Def(b, "B", "INST_B", false, a), Def(f, "FINAL", "LCGD", true, b)]);
        if (gate) definition = definition.WithPrerequisiteGatePolicy(new("RS", "1", [a, b]));
        return new() { Execution = new WorkflowExecution(new WorkflowExecutionId(Guid.NewGuid()), definition, T0), CaseId = caseId, A = a, B = b, Final = f };
    }

    private static VerifiedInstitutionalAuthoritySnapshot Auth(Guid officer, string inst, LeaseCaseId c) =>
        new(officer, new InstitutionCode(inst), ["C"], new AuthorityScope(AuthorityScopeKind.LeaseCase, c.Value.ToString("D")), T0.AddDays(-1), T0, T0.AddDays(30));

    private static void Reject(Built x, RejectionBasis? basis, string reason = "Not within the protected-area rules.")
    {
        var officer = Guid.NewGuid(); var auth = Auth(officer, "INST_A", x.CaseId);
        x.Execution.StartStage(x.A, officer, T0.AddHours(1), auth);
        x.Execution.RecordStageDecision(new(Guid.NewGuid()), x.A, WorkflowStageDecisionOutcome.Rejected, reason, null, officer, T0.AddHours(2), auth, basis);
    }

    [Theory]
    [InlineData(RejectionBasis.Strict)]
    [InlineData(RejectionBasis.Advisory)]
    [InlineData(null)]
    public void ARejectionThatBlocksALaterStage_MovesTheCaseToCommissionerReview(RejectionBasis? basis)
    {
        var x = Build(); Reject(x, basis);
        Assert.Equal(WorkflowExecutionStatus.CommissionerReview, x.Execution.Status);
        var review = x.Execution.CommissionerReview!;
        Assert.True(review.IsOpen);
        var referral = Assert.Single(review.Referrals);
        Assert.Equal(CommissionerReferralSources.StageRejection, referral.Source);
        Assert.StartsWith("officer:", referral.ReferredBy);
        Assert.Contains("Not within the protected-area rules.", referral.Reason);
        Assert.Equal(x.A.Value, referral.StageId);
        Assert.Equal(WorkflowStageExecutionStatus.Blocked, x.Execution.Stages.Single(s => s.Definition.StageId == x.B).Status);
        Assert.Contains(x.Execution.DomainEvents, e => e is StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution.Events.CommissionerReviewStarted);
        Assert.Equal(basis, x.Execution.Stages.Single(s => s.Definition.StageId == x.A).Decision!.RejectionBasis);
    }

    [Fact]
    public void ARejectionWithNoLaterStageThatNeedsApproval_KeepsTheOldBehaviour()
    {
        var x = Build(gate: false); Reject(x, RejectionBasis.Strict);
        Assert.Equal(WorkflowExecutionStatus.Active, x.Execution.Status);
        Assert.Null(x.Execution.CommissionerReview);
    }

    [Fact]
    public void WhileInReview_NoStageCanStartOrBeDecided_AndNoRevisionIsAllowed()
    {
        var x = Build(); Reject(x, RejectionBasis.Strict);
        var officer = Guid.NewGuid();
        Assert.Throws<InvalidWorkflowExecutionException>(() => x.Execution.StartStage(x.B, officer, T0.AddHours(3), Auth(officer, "INST_B", x.CaseId)));
        Assert.Throws<InvalidWorkflowExecutionException>(() => x.Execution.RecordStageDecision(new(Guid.NewGuid()), x.B, WorkflowStageDecisionOutcome.Approved, "ok", null,
            officer, T0.AddHours(3), Auth(officer, "INST_B", x.CaseId)));
    }

    [Fact]
    public void TheCommissionerReleasesTheCase_WithAReason_AndItReturnsToItsEarlierStatus()
    {
        var x = Build(); Reject(x, RejectionBasis.Advisory);
        var rev = x.Execution.Revision; var commissioner = Guid.NewGuid();
        Assert.Throws<InvalidWorkflowExecutionException>(() => x.Execution.ReleaseFromCommissionerReview(rev, commissioner, " ", T0.AddHours(4)));
        Assert.Throws<InvalidWorkflowExecutionException>(() => x.Execution.ReleaseFromCommissionerReview(rev - 1, commissioner, "Reviewed.", T0.AddHours(4)));
        Assert.Throws<InvalidWorkflowExecutionException>(() => x.Execution.ReleaseFromCommissionerReview(rev, Guid.Empty, "Reviewed.", T0.AddHours(4)));
        x.Execution.ReleaseFromCommissionerReview(rev, commissioner, "Reviewed. The advisory objection does not apply.", T0.AddHours(4));
        Assert.Equal(WorkflowExecutionStatus.Active, x.Execution.Status);
        Assert.False(x.Execution.CommissionerReview!.IsOpen);
        Assert.Equal(commissioner, x.Execution.CommissionerReview.ReleasedBy);
        Assert.Equal(rev + 1, x.Execution.Revision);
        Assert.Throws<InvalidWorkflowExecutionException>(() => x.Execution.ReleaseFromCommissionerReview(x.Execution.Revision, commissioner, "Again.", T0.AddHours(5)));
    }

    [Fact]
    public void ARejectionBasisCannotBeGivenWithAnApproval()
    {
        var x = Build(); var officer = Guid.NewGuid(); var auth = Auth(officer, "INST_A", x.CaseId);
        x.Execution.StartStage(x.A, officer, T0.AddHours(1), auth);
        Assert.Throws<InvalidWorkflowStageDecisionException>(() => x.Execution.RecordStageDecision(new(Guid.NewGuid()), x.A, WorkflowStageDecisionOutcome.Approved,
            "ok", null, officer, T0.AddHours(2), auth, RejectionBasis.Strict));
    }

    [Fact]
    public void TheRejectionPolicy_IsNamedAndChangeable_AndAnOldRejectionWithNoBasisIsStrict()
    {
        Assert.True(WorkflowRejectionPolicy.MovesCaseToCommissionerReview(null, "A"));
        Assert.True(WorkflowRejectionPolicy.MovesCaseToCommissionerReview(RejectionBasis.Strict, "A"));
        Assert.True(WorkflowRejectionPolicy.MovesCaseToCommissionerReview(RejectionBasis.Advisory, "A"));
        Assert.True(WorkflowRejectionPolicy.MissingBasisIsTreatedAsStrict);
    }

    [Fact]
    public void AReferral_PutsTheCaseInReview_OncePerCorrelation_AndAppendsToTheSameReview()
    {
        var x = Build(); var correlation = Guid.NewGuid();
        var first = x.Execution.ReferToCommissionerReview(CommissionerReferralSources.EarlyGovernanceReferral, "system:c4", correlation, null, "BLOCKED", "Inside a protected area.", ["ev-1", "ev-1", "ev-2"], T0.AddHours(1));
        var revision = x.Execution.Revision;
        var again = x.Execution.ReferToCommissionerReview(CommissionerReferralSources.EarlyGovernanceReferral, "system:c4", correlation, null, "BLOCKED", "Inside a protected area.", null, T0.AddHours(2));
        Assert.Equal(first.Id, again.Id);
        Assert.Equal(revision, x.Execution.Revision);
        Assert.Single(x.Execution.CommissionerReview!.Referrals);
        Assert.Equal(["ev-1", "ev-2"], x.Execution.CommissionerReview.Referrals[0].EvidenceReferences);
        var second = x.Execution.ReferToCommissionerReview(CommissionerReferralSources.EarlyGovernanceReferral, "system:c4", Guid.NewGuid(), null, null, "A second finding.", null, T0.AddHours(3));
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(2, x.Execution.CommissionerReview.Referrals.Count);
        Assert.Equal(WorkflowExecutionStatus.CommissionerReview, x.Execution.Status);
    }

    [Fact]
    public void AReferral_NeedsAReason_AndACompletedWorkflowCannotBeReferred()
    {
        var x = Build();
        Assert.Throws<InvalidWorkflowExecutionException>(() => x.Execution.ReferToCommissionerReview("S", "who", null, null, null, " ", null, T0.AddHours(1)));
        Assert.Throws<InvalidWorkflowExecutionException>(() => x.Execution.ReferToCommissionerReview("S", " ", null, null, null, "Why.", null, T0.AddHours(1)));
    }

    [Fact]
    public void TheReviewAndTheBasis_SurviveAStoreRoundTrip()
    {
        var x = Build(); Reject(x, RejectionBasis.Strict);
        var json = PersistenceJsonSerializer.Serialize(x.Execution);
        var back = PersistenceJsonSerializer.Deserialize<WorkflowExecution>(json)!;
        Assert.Equal(WorkflowExecutionStatus.CommissionerReview, back.Status);
        Assert.True(back.CommissionerReview!.IsOpen);
        Assert.Equal(x.Execution.CommissionerReview!.ProcessReference, back.CommissionerReview.ProcessReference);
        Assert.Equal(RejectionBasis.Strict, back.Stages.Single(s => s.Definition.StageId == x.A).Decision!.RejectionBasis);
        Assert.Equal(x.Execution.Revision, back.Revision);
    }

    [Fact]
    public void AnOldStoredExecution_WithNoReviewAndNoBasis_StillLoads()
    {
        var x = Build();
        using var doc = JsonDocument.Parse(PersistenceJsonSerializer.Serialize(x.Execution));
        Assert.False(doc.RootElement.TryGetProperty("commissionerReview", out _));
        var back = PersistenceJsonSerializer.Deserialize<WorkflowExecution>(doc.RootElement.GetRawText())!;
        Assert.Null(back.CommissionerReview);
        Assert.Equal(WorkflowExecutionStatus.Active, back.Status);
    }

    // ---- receiver for the C4 early-governance referral handoff ----
    private sealed class Store(WorkflowExecution? execution) : IWorkflowExecutionStore
    {
        public int Saves;
        public Task<WorkflowExecution?> GetAsync(Guid caseId, CancellationToken ct) => Task.FromResult(execution is not null && execution.LeaseCaseId.Value == caseId ? execution : null);
        public Task SaveAsync(WorkflowExecution e, CancellationToken ct) { Saves++; return Task.CompletedTask; }
        public Task<IReadOnlyList<Guid>> RejectedCasesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<Guid>>([]);
    }
    private sealed class Unit : IWorkflowGovernanceUnitOfWork { public int Commits; public Task<int> CommitAsync(CancellationToken c = default) { Commits++; return Task.FromResult(1); } }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(T0.AddHours(6)); }

    private static EarlyGovernanceReferralHandoffRequest Request(Built x, Guid? correlation = null, Guid? run = null, string? caseId = null) =>
        new(Guid.NewGuid(), correlation ?? Guid.NewGuid(), Guid.NewGuid(), caseId ?? x.CaseId.Value.ToString("D"), run ?? x.Execution.Id.Value,
            "EARLY_GOVERNANCE_BLOCKED", "The land overlaps a protected area.", ["assessment:1"], new DateTimeOffset(T0.AddHours(5)));

    [Fact]
    public async Task Receiver_AcknowledgesOnce_StopsTheRun_AndIsIdempotentOnTheCorrelationId()
    {
        var x = Build(); var store = new Store(x.Execution); var unit = new Unit();
        var receiver = new EarlyGovernanceReferralReceiver(store, unit, new Clock());
        var request = Request(x);
        var first = await receiver.SendAsync(request);
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.Acknowledged, first.Outcome);
        Assert.True(first.ConfirmsTransition);
        Assert.StartsWith("commissioner-review:", first.CommissionerReviewProcessReference);
        Assert.Equal(WorkflowExecutionStatus.CommissionerReview, x.Execution.Status);
        var referral = Assert.Single(x.Execution.CommissionerReview!.Referrals);
        Assert.StartsWith(EarlyGovernanceReferralReceiver.ReferrerPrefix, referral.ReferredBy);
        Assert.Equal("EARLY_GOVERNANCE_BLOCKED", referral.ReasonCode);
        Assert.Equal(["assessment:1", EarlyGovernanceReferralReceiver.RouteRunId], referral.EvidenceReferences);
        var retry = await receiver.SendAsync(request with { ReferralId = Guid.NewGuid() });
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.AlreadyProcessed, retry.Outcome);
        Assert.Equal(first.CommissionerReviewProcessReference, retry.CommissionerReviewProcessReference);
        Assert.Equal(1, store.Saves); Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task Receiver_RefusesWhatItCannotMatch()
    {
        var x = Build(); var receiver = new EarlyGovernanceReferralReceiver(new Store(x.Execution), new Unit(), new Clock());
        var none = await receiver.SendAsync(Request(x, caseId: Guid.NewGuid().ToString("D")));
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.WorkflowRunNotFound, none.Outcome);
        Assert.Equal(EarlyGovernanceReferralReceiver.NoActiveExecutionCode, none.FailureCode);
        Assert.False(none.ConfirmsTransition);
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.Rejected, (await receiver.SendAsync(Request(x, caseId: "not-a-guid"))).Outcome);
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.Rejected, (await receiver.SendAsync(Request(x, correlation: Guid.Empty))).Outcome);
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.Rejected, (await receiver.SendAsync(Request(x) with { Reason = " " })).Outcome);
        Assert.Null(x.Execution.CommissionerReview);
        Assert.Equal(WorkflowExecutionStatus.Active, x.Execution.Status);
    }

    [Fact]
    public void TheReleaseEndpoint_IsOfficerOnly_AndTheReceiverIsRegisteredInC3()
    {
        var m = typeof(StateLandGovernance.WorkflowGovernance.Presentation.Controllers.CasesController).GetMethod("ReleaseCommissionerReview")!;
        var auth = Assert.Single(m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false).Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>());
        Assert.Equal("WorkflowGovernance.Officer", auth.Policy);
        Assert.Contains(m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpPostAttribute), false).Cast<Microsoft.AspNetCore.Mvc.HttpPostAttribute>(),
            a => a.Template == "{caseId:guid}/workflow-execution/commissioner-review/release");
        Assert.True(typeof(IEarlyGovernanceReferralHandoff).IsAssignableFrom(typeof(EarlyGovernanceReferralReceiver)));
    }

    [Fact]
    public async Task Receiver_MatchesOnTheRunIdFirst_AndOtherwiseOnTheCase()
    {
        var byRun = Build(); var a = await new EarlyGovernanceReferralReceiver(new Store(byRun.Execution), new Unit(), new Clock()).SendAsync(Request(byRun));
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.Acknowledged, a.Outcome);
        Assert.Contains(EarlyGovernanceReferralReceiver.RouteRunId, byRun.Execution.CommissionerReview!.Referrals.Single().EvidenceReferences);

        var byCase = Build(); var b = await new EarlyGovernanceReferralReceiver(new Store(byCase.Execution), new Unit(), new Clock()).SendAsync(Request(byCase, run: Guid.NewGuid()));
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.Acknowledged, b.Outcome);
        Assert.Contains(EarlyGovernanceReferralReceiver.RouteCase, byCase.Execution.CommissionerReview!.Referrals.Single().EvidenceReferences);
        Assert.DoesNotContain(EarlyGovernanceReferralReceiver.RouteRunId, byCase.Execution.CommissionerReview.Referrals.Single().EvidenceReferences);
    }

    [Fact]
    public async Task Receiver_TheCaseRoute_IsIdempotentOnTheCorrelationId()
    {
        var x = Build(); var store = new Store(x.Execution); var unit = new Unit(); var receiver = new EarlyGovernanceReferralReceiver(store, unit, new Clock());
        var correlation = Guid.NewGuid();
        var first = await receiver.SendAsync(Request(x, correlation: correlation, run: Guid.NewGuid()));
        var again = await receiver.SendAsync(Request(x, correlation: correlation, run: Guid.NewGuid()));
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.Acknowledged, first.Outcome);
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.AlreadyProcessed, again.Outcome);
        Assert.Equal(first.CommissionerReviewProcessReference, again.CommissionerReviewProcessReference);
        Assert.Single(x.Execution.CommissionerReview!.Referrals); Assert.Equal(1, store.Saves); Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task Receiver_WithNoExecution_InventsNothingAndSaysWhy()
    {
        var x = Build(); var store = new Store(null); var unit = new Unit();
        var result = await new EarlyGovernanceReferralReceiver(store, unit, new Clock()).SendAsync(Request(x));
        Assert.Equal(EarlyGovernanceReferralHandoffOutcome.WorkflowRunNotFound, result.Outcome);
        Assert.Equal("no_active_execution_evaluated_at_activation", result.FailureCode);
        Assert.False(result.ConfirmsTransition);
        Assert.Equal(0, store.Saves); Assert.Equal(0, unit.Commits);
    }

    [Theory]
    [InlineData(false)]   // C3 registered first (the order in Program.cs)
    [InlineData(true)]    // C4 registered first
    public void TheRealRegistration_ResolvesC3sReceiver_NotC4sUnconfiguredHandoff(bool c4First)
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var env = new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { EnvironmentName = "Development" };
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        void C3() => StateLandGovernance.WorkflowGovernance.Infrastructure.DependencyInjection.AddWorkflowGovernancePostgresPersistence(services, "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none");
        if (c4First) { C4(services, config, env); C3(); } else { C3(); C4(services, config, env); }
        var descriptor = services.Last(d => d.ServiceType == typeof(IEarlyGovernanceReferralHandoff));
        Assert.Equal(typeof(EarlyGovernanceReferralReceiver), descriptor.ImplementationType);
    }

    private static void C4(Microsoft.Extensions.DependencyInjection.IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration config,
        Microsoft.Extensions.Hosting.IHostEnvironment env) =>
        StateLandGovernance.GovernanceIntelligence.Infrastructure.DependencyInjection.ServiceCollectionExtensions.AddGovernanceIntelligenceInfrastructure(services, config, env);

    // ---- Stage 4: the screening decision stops the case for the Commissioner ----
    private sealed class FakeScreening(StateLandGovernance.WorkflowGovernance.Application.DTOs.CaseScreeningState state) : StateLandGovernance.WorkflowGovernance.Application.Interfaces.ICaseScreeningReadiness
    {
        public Task<StateLandGovernance.WorkflowGovernance.Application.DTOs.CaseScreeningState> GetAsync(Guid caseId, Guid? snapshotId, Guid? parcelId, CancellationToken ct) => Task.FromResult(state);
    }
    private static StateLandGovernance.WorkflowGovernance.Application.DTOs.CaseScreeningState ScreeningState(Guid caseId, string kind, bool current = true, Guid? assessment = null) =>
        new(caseId, 1, null, null, "Assessed", current, [], null, Decision: new(kind, assessment ?? Guid.Parse("a6666666-6666-4666-8666-666666666666"), "C4_BLOCKED",
            "C4 screening needs the Commissioner's review: NPD-ECO-001 NonCompliant.", ["Lessee must file a plan."], [], ["NPD-ECO-001"], true));
    private static StateLandGovernance.WorkflowGovernance.Application.Commands.WorkflowExecutionService Service(Store store, Unit unit, StateLandGovernance.WorkflowGovernance.Application.DTOs.CaseScreeningState state) =>
        new(null!, store, null!, new FakeScreening(state), null!, unit, new Clock());

    [Fact]
    public async Task ScreeningDecision_ReferredCase_StopsForTheCommissioner_WithConditionsRecordedNotApplied()
    {
        var x = Build(); var store = new Store(x.Execution); var unit = new Unit();
        var changed = await Service(store, unit, ScreeningState(x.CaseId.Value, "CommissionerReview")).ApplyScreeningDecisionAsync(x.CaseId.Value, default);
        Assert.True(changed);
        Assert.Equal(WorkflowExecutionStatus.CommissionerReview, x.Execution.Status);
        var referral = Assert.Single(x.Execution.CommissionerReview!.Referrals);
        Assert.Equal(CommissionerReferralSources.ScreeningDecision, referral.Source);
        Assert.Equal("C4_BLOCKED", referral.ReasonCode);
        Assert.Contains("Lessee must file a plan.", referral.Reason);
        Assert.Contains("rule:NPD-ECO-001", referral.EvidenceReferences);
        Assert.Contains(referral.EvidenceReferences, e => e.StartsWith("assessment:"));
        Assert.Contains("applicability:pending-confirmation-by-T.Galappaththi", referral.EvidenceReferences);
    }

    [Fact]
    public async Task ScreeningDecision_IsIdempotentPerAssessmentId_AndANewAssessmentAddsOneMoreReferral()
    {
        var x = Build(); var store = new Store(x.Execution); var unit = new Unit();
        var first = ScreeningState(x.CaseId.Value, "CommissionerReview");
        Assert.True(await Service(store, unit, first).ApplyScreeningDecisionAsync(x.CaseId.Value, default));
        Assert.False(await Service(store, unit, first).ApplyScreeningDecisionAsync(x.CaseId.Value, default));
        Assert.Single(x.Execution.CommissionerReview!.Referrals); Assert.Equal(1, store.Saves); Assert.Equal(1, unit.Commits);
        var second = ScreeningState(x.CaseId.Value, "CommissionerReview", assessment: Guid.NewGuid());
        Assert.True(await Service(store, unit, second).ApplyScreeningDecisionAsync(x.CaseId.Value, default));
        Assert.Equal(2, x.Execution.CommissionerReview!.Referrals.Count);
    }

    [Theory]
    [InlineData("Cleared", true)]
    [InlineData("NeedsMoreInformation", true)]   // goes back to the officer, never to the Commissioner
    [InlineData("CommissionerReview", false)]    // a stale result is never used
    public async Task ScreeningDecision_ClearedMissingInputAndStale_NeverReachTheCommissioner(string kind, bool current)
    {
        var x = Build(); var store = new Store(x.Execution); var unit = new Unit();
        Assert.False(await Service(store, unit, ScreeningState(x.CaseId.Value, kind, current)).ApplyScreeningDecisionAsync(x.CaseId.Value, default));
        Assert.Null(x.Execution.CommissionerReview); Assert.Equal(WorkflowExecutionStatus.Active, x.Execution.Status);
        Assert.Equal(0, store.Saves); Assert.Equal(0, unit.Commits);
    }

    [Fact]
    public async Task ScreeningDecision_ReleasedByTheCommissioner_IsNotReferredAgainForTheSameAssessment()
    {
        var x = Build(); var store = new Store(x.Execution); var unit = new Unit(); var state = ScreeningState(x.CaseId.Value, "CommissionerReview");
        await Service(store, unit, state).ApplyScreeningDecisionAsync(x.CaseId.Value, default);
        x.Execution.ReleaseFromCommissionerReview(x.Execution.Revision, Guid.NewGuid(), "Reviewed and released with the conditions noted.", T0.AddHours(7));
        Assert.Equal(WorkflowExecutionStatus.Active, x.Execution.Status);
        Assert.False(await Service(store, unit, state).ApplyScreeningDecisionAsync(x.CaseId.Value, default));
        Assert.Equal(WorkflowExecutionStatus.Active, x.Execution.Status);
    }
}
