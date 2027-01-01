namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories;

/// <summary>
/// The planner's routing blocker must say WHY nothing was selected: (a) no approved routing policy
/// exists, (b) an approved policy exists but facts it needs are missing or blank (named by key),
/// or (c) the facts are present but the policy has no rule for their values. Selection itself is
/// unchanged, and only fact keys are ever named. Every fixture is explicitly synthetic.
/// </summary>
public sealed class RoutingBlockerDiagnosisTests
{
    private static readonly Dictionary<string, string> FourKeys = new()
    {
        ["district"] = "*", ["divisional_secretariat_division"] = "*", ["land_location"] = "*", ["proposed_land_use"] = "*"
    };
    private const string FourKeyList = "district, divisional_secretariat_division, land_location, proposed_land_use";

    private static RoutingPolicyDto Policy(string id = "TEST-ROUTING", string version = "1", string source = "TEST ONLY",
        Guid? approver = null, DateTime? from = null, DateTime? until = null,
        IReadOnlyDictionary<string, string>? applicable = null,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? aliases = null) =>
        new(id, version, source, approver ?? Guid.NewGuid(), from ?? DateTime.UtcNow.AddDays(-1), until,
            applicable ?? FourKeys, ["TEST_A"], true, 10, 8, 5, "TestReviewer", "TestDS", "TestLC", ["TEST evidence"], null, aliases);

    private static IReadOnlyList<string> Explain(IReadOnlyList<RoutingPolicyDto> policies, Dictionary<string, string> facts) =>
        RoutingPolicyDiagnosis.Explain(policies, facts, DateTime.UtcNow);

    private static bool IsRoutingBlocker(string message) =>
        message.Contains("routing polic", StringComparison.OrdinalIgnoreCase)
        || message.Contains("routing rules", StringComparison.OrdinalIgnoreCase);

    // ---- (a) no approved routing policy ------------------------------------------------------

    [Fact]
    public void NoPolicyAtAllIsReportedAsNoApprovedPolicyNotAsMissingFacts()
    {
        var message = Assert.Single(Explain([], []));
        Assert.StartsWith("No approved routing policy exists", message);
        Assert.DoesNotContain("missing or blank", message);
        Assert.NotEqual(RoutingPolicyDiagnosis.Generic, message);
    }

    [Fact]
    public void AnUnapprovedPolicyCountsAsNoApprovedPolicy()
    {
        var message = Assert.Single(Explain([Policy(approver: Guid.Empty)], []));
        Assert.StartsWith("No approved routing policy is in effect", message);
        Assert.Contains("1 routing policy version(s) exist", message);
    }

    [Fact]
    public void APolicyWithoutASourceReferenceCountsAsNoApprovedPolicy()
    {
        var message = Assert.Single(Explain([Policy(source: "  ")], []));
        Assert.StartsWith("No approved routing policy is in effect", message);
    }

    [Fact]
    public void APolicyNotYetEffectiveOrAlreadyExpiredCountsAsNoApprovedPolicy()
    {
        var future = Policy(version: "1", from: DateTime.UtcNow.AddDays(5));
        var expired = Policy(version: "2", from: DateTime.UtcNow.AddDays(-9), until: DateTime.UtcNow.AddDays(-1));
        var message = Assert.Single(Explain([future, expired], []));
        Assert.StartsWith("No approved routing policy is in effect", message);
        Assert.Contains("2 routing policy version(s) exist", message);
    }

    // ---- (b) approved policy, missing or blank facts ----------------------------------------

    [Fact]
    public void AnApprovedPolicyWithEveryFactMissingNamesAllFourKeysInOrder()
    {
        var message = Assert.Single(Explain([Policy()], []));
        Assert.Contains($"missing or blank: {FourKeyList}.", message);
        Assert.StartsWith("Routing policy TEST-ROUTING 1 cannot be applied", message);
        Assert.DoesNotContain("No approved routing policy", message);
    }

    [Fact]
    public void OnlyTheMissingKeysAreNamedAndPresentOnesAreNot()
    {
        var facts = new Dictionary<string, string> { ["district"] = "TEST-DISTRICT", ["proposed_land_use"] = "TEST-USE" };
        var message = Assert.Single(Explain([Policy()], facts));
        Assert.Contains("missing or blank: divisional_secretariat_division, land_location.", message);
        Assert.DoesNotContain("district,", message);
        Assert.DoesNotContain("proposed_land_use", message);
    }

    [Fact]
    public void ABlankValueIsTreatedAsMissingExactlyLikeTheMatcherDoes()
    {
        var facts = new Dictionary<string, string>
        {
            ["district"] = "   ", ["divisional_secretariat_division"] = "TEST-DS",
            ["land_location"] = "TEST-LOC", ["proposed_land_use"] = "TEST-USE"
        };
        Assert.False(RoutingPolicyApplicability.Matches(Policy(), facts));
        var message = Assert.Single(Explain([Policy()], facts));
        Assert.Contains("missing or blank: district.", message);
    }

    [Fact]
    public void FactValuesAreNeverEchoedOnlyTheirKeys()
    {
        var facts = new Dictionary<string, string> { ["district"] = "SECRET-DISTRICT-VALUE", ["land_location"] = "SECRET-LOCATION-VALUE" };
        var all = string.Join(" ", Explain([Policy()], facts));
        Assert.DoesNotContain("SECRET-DISTRICT-VALUE", all);
        Assert.DoesNotContain("SECRET-LOCATION-VALUE", all);
    }

    [Fact]
    public void KeysAreListedInAStableOrderWhateverTheDictionaryInsertionOrder()
    {
        var reversed = new Dictionary<string, string>
        {
            ["proposed_land_use"] = "*", ["land_location"] = "*", ["divisional_secretariat_division"] = "*", ["district"] = "*"
        };
        var message = Assert.Single(Explain([Policy(applicable: reversed)], []));
        Assert.Contains($"missing or blank: {FourKeyList}.", message);
    }

    // ---- (c) facts present, policy has no rule for their values ------------------------------

    [Fact]
    public void PresentButUnmatchedValuesAreNotCalledMissing()
    {
        var policy = Policy(applicable: new Dictionary<string, string> { ["district"] = "TEST-DISTRICT-A" });
        var message = Assert.Single(Explain([policy], new() { ["district"] = "TEST-DISTRICT-B" }));
        Assert.Contains("has no rule for the verified value of: district.", message);
        Assert.DoesNotContain("missing or blank", message);
    }

    [Fact]
    public void AnAliasedValueIsNotReportedAsUnmatchedBecauseTheMatcherItselfIsReused()
    {
        var policy = Policy(
            applicable: new Dictionary<string, string> { ["district"] = "TEST-DISTRICT-A", ["proposed_land_use"] = "TEST-USE-A" },
            aliases: new Dictionary<string, IReadOnlyList<string>> { ["district"] = ["TEST-DISTRICT-B"] });
        var facts = new Dictionary<string, string> { ["district"] = "TEST-DISTRICT-B", ["proposed_land_use"] = "TEST-USE-OTHER" };
        var message = Assert.Single(Explain([policy], facts));
        Assert.Contains("has no rule for the verified value of: proposed_land_use.", message);
        Assert.DoesNotContain("district", message);
    }

    [Fact]
    public void MissingAndUnmatchedKeysOfOnePolicyAreReportedSeparately()
    {
        var policy = Policy(applicable: new Dictionary<string, string> { ["district"] = "TEST-DISTRICT-A", ["land_location"] = "*" });
        var messages = Explain([policy], new() { ["district"] = "TEST-DISTRICT-B" });
        Assert.Equal(2, messages.Count);
        Assert.Contains(messages, m => m.Contains("missing or blank: land_location."));
        Assert.Contains(messages, m => m.Contains("no rule for the verified value of: district."));
    }

    [Fact]
    public void APolicyWithNoApplicabilityConditionsIsSaidToBeUnselectable()
    {
        var message = Assert.Single(Explain([Policy(applicable: new Dictionary<string, string>())], []));
        Assert.Contains("has no applicability conditions", message);
    }

    [Fact]
    public void SeveralApprovedPoliciesEachGetTheirOwnSentenceInIdentifierOrder()
    {
        var second = Policy(id: "TEST-ROUTING-B", applicable: new Dictionary<string, string> { ["district"] = "*" });
        var first = Policy(id: "TEST-ROUTING-A");
        var messages = Explain([second, first], []);
        Assert.Equal(2, messages.Count);
        Assert.StartsWith("Routing policy TEST-ROUTING-A", messages[0]);
        Assert.StartsWith("Routing policy TEST-ROUTING-B", messages[1]);
    }

    [Fact]
    public void TheMatcherItselfIsUnchangedAllFourFactsPresentStillMatchesAnyValue()
    {
        var facts = new Dictionary<string, string>
        {
            ["district"] = "TEST-1", ["divisional_secretariat_division"] = "TEST-2",
            ["land_location"] = "TEST-3", ["proposed_land_use"] = "TEST-4"
        };
        Assert.True(RoutingPolicyApplicability.Matches(Policy(), facts));
        Assert.False(RoutingPolicyApplicability.Matches(Policy(), new Dictionary<string, string>(facts) { ["land_location"] = "" }));
    }

    // ---- through the real planner ------------------------------------------------------------

    private sealed class Planner
    {
        public readonly ProjectWorkflowExecutionSliceTests.PlanStore Plans = new();
        public readonly Guid CaseId;
        private readonly WorkflowPlanningService _service;

        public Planner(string factCode = "SurveyPlan.PlanNumber", string factValue = "SP-2026-9901")
        {
            var actor = Guid.NewGuid();
            var f = ScreeningOrchestrationTests.CreateCaseWithVerifiedSnapshot(actorId: actor, factCode: factCode, factValue: factValue);
            var cases = new InMemoryLeaseCaseRepository(); var analyses = new InMemoryDocumentAnalysisRepository();
            var documents = new InMemoryGovernedDocumentRepository();
            cases.AddAsync(f.LeaseCase).GetAwaiter().GetResult();
            analyses.AddAsync(f.Analysis).GetAwaiter().GetResult();
            documents.AddAsync(f.Document).GetAwaiter().GetResult();
            CaseId = f.LeaseCase.Id.Value;
            _service = new(cases, analyses, documents, Plans, new ProjectWorkflowExecutionSliceTests.Unit(), TimeProvider.System, null, null);
        }

        public async Task<IReadOnlyList<string>> RoutingBlockersAsync() =>
            (await _service.GetAsync(CaseId, null, default)).MissingInputs.Where(IsRoutingBlocker).ToList();
    }

    [Fact]
    public async Task PlannerWithNoPolicyReportsNoApprovedPolicyAndNotTheOldGenericLine()
    {
        var blockers = await new Planner().RoutingBlockersAsync();
        Assert.StartsWith("No approved routing policy exists", Assert.Single(blockers));
        Assert.DoesNotContain(RoutingPolicyDiagnosis.Generic, blockers);
    }

    [Fact]
    public async Task PlannerWithOnlyAnUnapprovedPolicyReportsNoPolicyInEffect()
    {
        var planner = new Planner();
        planner.Plans.Policies.Add(Policy(approver: Guid.Empty));
        Assert.StartsWith("No approved routing policy is in effect", Assert.Single(await planner.RoutingBlockersAsync()));
    }

    [Fact]
    public async Task PlannerNamesEveryMissingFactKeyWhenAnApprovedPolicyCannotBeApplied()
    {
        var planner = new Planner();   // the snapshot carries only SurveyPlan.PlanNumber
        planner.Plans.Policies.Add(Policy());
        var blocker = Assert.Single(await planner.RoutingBlockersAsync());
        Assert.Contains($"missing or blank: {FourKeyList}.", blocker);
    }

    [Fact]
    public async Task PlannerNamesOnlyTheKeysThatAreStillMissing()
    {
        var planner = new Planner(factCode: "district", factValue: "TEST-DISTRICT");
        planner.Plans.Policies.Add(Policy());
        var blocker = Assert.Single(await planner.RoutingBlockersAsync());
        Assert.Contains("missing or blank: divisional_secretariat_division, land_location, proposed_land_use.", blocker);
    }

    [Fact]
    public async Task PlannerSeparatesAPresentButUnmatchedValueFromAMissingOne()
    {
        var planner = new Planner(factCode: "district", factValue: "TEST-DISTRICT-B");
        planner.Plans.Policies.Add(Policy(applicable: new Dictionary<string, string> { ["district"] = "TEST-DISTRICT-A" }));
        var blocker = Assert.Single(await planner.RoutingBlockersAsync());
        Assert.Contains("no rule for the verified value of: district.", blocker);
    }

    [Fact]
    public async Task PlannerSelectionIsUnchangedAMatchingPolicyRaisesNoRoutingBlockerAtAll()
    {
        var planner = new Planner();
        planner.Plans.Policies.Add(Policy(applicable: new Dictionary<string, string> { ["SurveyPlan.PlanNumber"] = "SP-2026-9901" }));
        Assert.Empty(await planner.RoutingBlockersAsync());
    }

    [Fact]
    public async Task PlannerStillReportsTwoMatchingPoliciesAsAmbiguousNotAsMissingFacts()
    {
        var planner = new Planner();
        var applicable = new Dictionary<string, string> { ["SurveyPlan.PlanNumber"] = "*" };
        var sameInstant = DateTime.UtcNow.AddDays(-1);   // the planner keeps only the newest EffectiveFrom, so tie them
        planner.Plans.Policies.Add(Policy(id: "TEST-ROUTING-A", from: sameInstant, applicable: applicable));
        planner.Plans.Policies.Add(Policy(id: "TEST-ROUTING-B", from: sameInstant, applicable: applicable));
        var blocker = Assert.Single(await planner.RoutingBlockersAsync());
        Assert.StartsWith("Applicable routing rules are ambiguous", blocker);
    }
}
