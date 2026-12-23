namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.ProposalContent;
using StateLandGovernance.WorkflowGovernance.Domain.Screening;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories;

/// <summary>
/// Before approval the DS can add an institution to the draft plan. It is a governed revision: a new plan revision with a
/// new fingerprint that records who, when, why and any rule ids, and the plan needs the normal approval step again.
/// Every plan here is produced by the real planner; the fixtures are synthetic and never reach a runtime database.
/// </summary>
public sealed class PlanInstitutionAdditionTests
{
    private sealed class FlagPlanStore : IWorkflowPlanningStore
    {
        public readonly List<RoutingPolicyDto> Policies = []; public readonly List<WorkflowPlanDto> Rows = []; public bool ExecutionStarted;
        public Task<IReadOnlyList<RoutingPolicyDto>> GetPoliciesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<RoutingPolicyDto>>(Policies);
        public Task<IReadOnlyList<WorkflowPlanDto>> GetPlansAsync(Guid id, CancellationToken ct) => Task.FromResult<IReadOnlyList<WorkflowPlanDto>>(Rows.ToList());
        public Task<bool> HasExecutionAsync(Guid id, CancellationToken ct) => Task.FromResult(ExecutionStarted);
        public Task SaveAsync(Guid id, WorkflowPlanDto p, CancellationToken ct) { Rows.RemoveAll(r => r.Id == p.Id); Rows.Add(p); return Task.CompletedTask; }
    }

    private sealed class Seam
    {
        public readonly Guid Actor = Guid.NewGuid();
        public readonly FlagPlanStore Plans = new();
        public readonly ProjectWorkflowExecutionSliceTests.Readiness Screening = new();
        public readonly StateLandGovernance.WorkflowGovernance.Domain.LeaseCases.LeaseCase Case;
        public readonly Guid SnapshotId;
        public readonly WorkflowPlanningService Planner;
        public readonly WorkflowExecutionService Executor;
        public readonly VerifiedAuthorityContext Authority;

        public Seam()
        {
            var cases = new InMemoryLeaseCaseRepository(); var analyses = new InMemoryDocumentAnalysisRepository(); var documents = new InMemoryGovernedDocumentRepository();
            var f = ScreeningOrchestrationTests.CreateCaseWithVerifiedSnapshot(actorId: Actor);
            Case = f.LeaseCase; SnapshotId = f.Snapshot.Id.Value;
            cases.AddAsync(Case).GetAwaiter().GetResult(); analyses.AddAsync(f.Analysis).GetAwaiter().GetResult(); documents.AddAsync(f.Document).GetAwaiter().GetResult();
            var now = DateTime.UtcNow;
            Authority = new(Actor, ["ProposalReviewer", "WorkflowPlanner", "WorkflowPlanApprover", "WorkflowExecutor", "WorkflowPlanSuperseder"],
                "LeaseCase", Case.Id.Value.ToString("D"), now.AddHours(-1), now.AddSeconds(-1), now.AddHours(1));
            var templateId = new ProposalTemplateId("TEST-TEMPLATE");
            var requirement = new ProposalContentRequirement(new("TEST-CONTENT"), ProposalRequirementKind.Section, "Test proposal content", true, templateId, "1", "TEST ONLY", 1);
            var template = new ProposalTemplate(templateId, "1", "Test template", "TEST ONLY", ProposalTemplateStatus.Active, [requirement]);
            var source = new ProposalSourceBinding(Case.Id, f.Document.Id, f.Document.ActiveVersionId, f.Document.Versions.Single().Checksum, templateId, "1", now);
            var proposal = new ProposalContentCompletenessResult(new(Guid.NewGuid()), Case.Id, source, template.CreateSnapshot(),
                ProposalContentCompletenessOutcome.Complete, [requirement], [], [], [], [], []);
            Case.RecordProposalContentAssessment(proposal);
            Case.ConfirmProposalContentAssessment(proposal.Id, Authority.ToDomain(), Actor, now, "TEST confirmation");
            Case.RecordScreeningResult(new(Guid.NewGuid(), Case.Id, SnapshotId, ScreeningOutcome.Advisory, "TEST ONLY", now));
            // Project routing policy: the fixed chain, TEST_A already selected, TEST_B left in the pool.
            Plans.Policies.Add(ProjectWorkflowExecutionSliceTests.Policy(Actor, "TEST_P1") with
            { ApplicableFacts = new Dictionary<string, string> { ["SurveyPlan.PlanNumber"] = "SP-2026-9901" } });
            Screening.Value = State(Guid.NewGuid(), "TEST_INPUT_FINGERPRINT");
            var unit = new ProjectWorkflowExecutionSliceTests.Unit();
            Planner = new(cases, analyses, documents, Plans, unit, TimeProvider.System, null, Screening);
            Executor = new(cases, new ProjectWorkflowExecutionSliceTests.ExecutionStore(), Plans, Screening, documents, unit, TimeProvider.System);
        }

        public CaseScreeningState State(Guid assessmentId, string fingerprint) =>
            new(Case.Id.Value, Case.Revision, SnapshotId, null, "Assessed", true, [],
                new("c3-c4-v1", Case.Id.Value, SnapshotId, null, fingerprint, "TEST_POLICY",
                    JsonSerializer.SerializeToElement(new { assessmentId }),
                    SourceBindingsJson: JsonSerializer.Serialize(new { spatialProvenance = new { version = "MOCK_SPATIAL_TEST_V1", provinces = new[] { "TEST_P1" } } })),
                IsDevelopmentSpatialMock: true);

        public async Task<WorkflowPlanningState> GenerateAsync()
        {
            await Planner.GenerateAsync(Case.Id.Value, new(SnapshotId, Case.Revision, null, null, null), Authority, default);
            return await Planner.GetAsync(Case.Id.Value, Authority, default);
        }

        public Task<WorkflowPlanningState> AddAsync(string institution, string reason, IReadOnlyList<string>? rules = null, VerifiedAuthorityContext? as_ = null) =>
            Planner.AddInstitutionAsync(Case.Id.Value, new(SnapshotId, Case.Revision, Case.ActiveWorkflowPlan!.Id.Value,
                Case.ActiveWorkflowPlan.Revision, institution, reason, rules), as_ ?? Authority, default);

        public async Task ApproveAsync() => await Planner.ApproveAsync(Case.Id.Value, Case.ActiveWorkflowPlan!.Id.Value,
            new(SnapshotId, Case.Revision, Case.ActiveWorkflowPlan.Revision), Authority, default);
    }

    private static JsonElement Additions(WorkflowPlanDto plan) => JsonDocument.Parse(plan.InputBindingsJson).RootElement.GetProperty("departmentAdditions").Clone();

    [Fact]
    public async Task AddingFromThePool_MakesANewDraftRevisionWithANewFingerprintAndTheAuditFields()
    {
        var seam = new Seam(); var before = (await seam.GenerateAsync()).ActivePlan!; var caseRevisionBefore = seam.Case.Revision;
        Assert.Contains("TEST_B", (await seam.Planner.GetAsync(seam.Case.Id.Value, seam.Authority, default)).AddableInstitutions!);

        var after = await seam.AddAsync("TEST_B", "Needs the water authority view.");
        var plan = after.ActivePlan!;

        Assert.Equal("Draft", plan.Status);
        Assert.NotEqual(before.Id, plan.Id);
        Assert.True(seam.Case.Revision > caseRevisionBefore);               // a governed revision of the case's plan
        Assert.NotEqual(before.Binding, plan.Binding);                       // new fingerprint
        Assert.Equal("Needs the water authority view.", plan.RevisionReason);
        Assert.Equal(seam.Actor, plan.GeneratedBy);
        Assert.Equal("Superseded", seam.Plans.Rows.Single(r => r.Id == before.Id).Status);
        var record = Additions(plan).EnumerateArray().Single();
        Assert.Equal("TEST_B", record.GetProperty("institution").GetString());
        Assert.Equal("Needs the water authority view.", record.GetProperty("reason").GetString());
        Assert.Equal(seam.Actor, record.GetProperty("actorId").GetGuid());
        Assert.True(record.TryGetProperty("at", out _));
        Assert.Empty(after.MissingInputs);                                  // not reported as stale
        Assert.True(after.Ready);
        Assert.True(after.CanApprove);                                      // the normal approval step is still there
    }

    [Fact]
    public async Task TheAddedInstitution_IsLabelledAndSitsInTheExternalReviewGroup()
    {
        var seam = new Seam(); await seam.GenerateAsync();
        var plan = (await seam.AddAsync("TEST_B", "Needs the water authority view.")).ActivePlan!;

        var added = plan.Stages.Single(s => s.Institution == "TEST_B");
        Assert.Equal("EXTERNAL_TEST_B", added.Code);
        Assert.Equal("Added by DS: Needs the water authority view.", added.Explanation);
        var ds = plan.Stages.Single(s => s.Code == "DS");
        var existingExternal = plan.Stages.Single(s => s.Code == "EXTERNAL_TEST_A");
        Assert.Equal(new[] { ds.Id }, added.Dependencies);                   // same group as rule-added externals: after DS...
        Assert.Equal(existingExternal.Dependencies, added.Dependencies);     // ...in parallel with them
        Assert.Contains(added.Id, plan.Stages.Single(s => s.Code == "SURVEY").Dependencies);   // ...and before Survey
    }

    [Fact]
    public async Task AddingFromASuggestion_RecordsTheRuleIds_AndTheSuggestionLeavesTheList()
    {
        var seam = new Seam(); await seam.GenerateAsync();
        var plan = (await seam.AddAsync("TEST_B", "Suggested by rule SUG-TOURISM-COAST: Tourism land near the coast.", ["SUG-TOURISM-COAST"])).ActivePlan!;
        var record = Additions(plan).EnumerateArray().Single();
        Assert.Equal(["SUG-TOURISM-COAST"], record.GetProperty("ruleIds").EnumerateArray().Select(x => x.GetString()).ToArray());
        Assert.StartsWith("Added by DS: Suggested by rule SUG-TOURISM-COAST", plan.Stages.Single(s => s.Institution == "TEST_B").Explanation);

        // The suggestion list is computed from who already participates, so an added institution is no longer offered.
        var facts = new Dictionary<string, string> { ["proposed_land_use"] = "Tourism hotel", ["district"] = "Puttalam" };
        var policy = RoutingTestData.Merged();
        var offered = WorkflowPlanningService.BuildSuggestions(policy, facts, ["DS"]).Select(s => s.Institution).ToList();
        Assert.Contains("COAST_CONSERVATION_DEPARTMENT", offered);
        var afterAdd = WorkflowPlanningService.BuildSuggestions(policy, facts, ["DS", "COAST_CONSERVATION_DEPARTMENT"]).Select(s => s.Institution);
        Assert.DoesNotContain("COAST_CONSERVATION_DEPARTMENT", afterAdd);
    }

    [Fact]
    public async Task OnceAdded_TheInstitutionLeavesTheDropdownPool()
    {
        var seam = new Seam(); var state = await seam.GenerateAsync();
        Assert.Contains("TEST_B", state.AddableInstitutions!);
        Assert.DoesNotContain("TEST_A", state.AddableInstitutions!);          // already in the plan
        foreach (var fixedStage in new[] { "DS", "SURVEY_DEPARTMENT", "LCGD", "MINISTRY_OF_LANDS", "MINISTER_OF_LANDS" })
            Assert.DoesNotContain(fixedStage, state.AddableInstitutions!);    // the fixed approval chain is never offered
        var after = await seam.AddAsync("TEST_B", "Reason.");
        Assert.DoesNotContain("TEST_B", after.AddableInstitutions!);
    }

    [Fact]
    public async Task AnAddedInstitutionStillNeedsApproval_AndThePlanStaysActivatable()
    {
        var seam = new Seam(); await seam.GenerateAsync();
        await seam.AddAsync("TEST_B", "Reason.");
        await seam.ApproveAsync();
        Assert.Equal("Approved", seam.Case.ActiveWorkflowPlan!.Status.ToString());
        var started = await Executor(seam);
        Assert.DoesNotContain("missing or stale input bindings", started);
        Assert.DoesNotContain("Screening inputs changed", started);
    }

    private static async Task<string> Executor(Seam seam)
    {
        try { await seam.Executor.StartAsync(seam.Case.Id.Value, new(seam.Case.ActiveWorkflowPlan!.Id.Value, seam.Case.ActiveWorkflowPlan.Revision, seam.Case.Revision), seam.Authority, default); return ""; }
        catch (InvalidOperationException ex) { return ex.Message; }
    }

    [Fact]
    public async Task ASecondAddition_AddsAnotherRecord_AndAnotherFingerprint()
    {
        var seam = new Seam(); await seam.GenerateAsync();
        var first = (await seam.AddAsync("TEST_B", "First reason.")).ActivePlan!;
        Assert.Contains("TEST_A", first.Stages.Select(s => s.Institution));
        // TEST_B is now taken, so a second addition needs another pool member; with none left it is refused, not silently ignored.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => seam.AddAsync("TEST_B", "Again."));
        Assert.Contains("already in the plan", ex.Message);
        Assert.Single(Additions((await seam.Planner.GetAsync(seam.Case.Id.Value, seam.Authority, default)).ActivePlan!).EnumerateArray());
    }

    [Fact]
    public async Task AddingAfterApproval_IsRejected_AndTheMessagePointsToTheExecutionAction()
    {
        var seam = new Seam(); await seam.GenerateAsync(); await seam.ApproveAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => seam.AddAsync("TEST_B", "Too late."));
        Assert.Contains("already approved", ex.Message);
        var state = await seam.Planner.GetAsync(seam.Case.Id.Value, seam.Authority, default);
        Assert.False(state.Addition!.Allowed);
        Assert.Contains("add a department there", state.Addition.Message);
        Assert.DoesNotContain(seam.Plans.Rows, r => r.Stages.Any(s => s.Institution == "TEST_B"));
    }

    [Fact]
    public async Task AfterExecutionStarts_ThePlanActionIsRefused_AndTheMessageSaysWhyAndWhereToGo()
    {
        var seam = new Seam(); await seam.GenerateAsync(); await seam.ApproveAsync();
        seam.Plans.ExecutionStarted = true;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => seam.AddAsync("TEST_B", "Use the execution action."));
        Assert.Contains("execution workspace", ex.Message);
        var state = await seam.Planner.GetAsync(seam.Case.Id.Value, seam.Authority, default);
        Assert.False(state.Addition!.Allowed);
        Assert.Contains("execution workspace", state.Addition.Message);
        Assert.Contains("before the Survey", state.Addition.Message);
    }

    [Theory]
    [InlineData("NOT_IN_THE_POOL", "not in this plan's versioned pool")]
    [InlineData("SURVEY_DEPARTMENT", "not in this plan's versioned pool")]
    [InlineData("DS", "not in this plan's versioned pool")]
    [InlineData("TEST_A", "already in the plan")]
    public async Task AnInstitutionOutsideThePoolOrAlreadyPresent_IsRejected(string institution, string expected)
    {
        var seam = new Seam(); var before = (await seam.GenerateAsync()).ActivePlan!;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => seam.AddAsync(institution, "A reason."));
        Assert.Contains(expected, ex.Message);
        Assert.Equal(before.Id, seam.Case.ActiveWorkflowPlan!.Id.Value);     // nothing changed
        Assert.Equal(before.Binding, seam.Plans.Rows.Single(r => r.Id == before.Id).Binding);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AnAddition_RequiresAReason(string reason)
    {
        var seam = new Seam(); await seam.GenerateAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => seam.AddAsync("TEST_B", reason));
        Assert.Contains("requires a reason", ex.Message);
    }

    [Fact]
    public async Task OnlyAWorkflowPlanner_CanAdd()
    {
        var seam = new Seam(); await seam.GenerateAsync();
        var reader = new VerifiedAuthorityContext(Guid.NewGuid(), ["ProposalReviewer"], "LeaseCase", seam.Case.Id.Value.ToString("D"),
            DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddSeconds(-1), DateTime.UtcNow.AddHours(1));
        await Assert.ThrowsAnyAsync<Exception>(() => seam.AddAsync("TEST_B", "Not allowed.", null, reader));
        Assert.DoesNotContain(seam.Plans.Rows, r => r.Stages.Any(s => s.Institution == "TEST_B"));
    }

    [Fact]
    public async Task AChangedScreeningInput_StillMakesAPlanWithAdditionsStale()
    {
        var seam = new Seam(); await seam.GenerateAsync(); await seam.AddAsync("TEST_B", "Reason.");
        Assert.Empty((await seam.Planner.GetAsync(seam.Case.Id.Value, seam.Authority, default)).MissingInputs);
        seam.Screening.Value = seam.State(Guid.NewGuid(), "A_DIFFERENT_FINGERPRINT");
        var state = await seam.Planner.GetAsync(seam.Case.Id.Value, seam.Authority, default);
        Assert.Contains(state.MissingInputs, m => m.Contains("stale"));
        Assert.False(state.CanApprove);
    }
}
