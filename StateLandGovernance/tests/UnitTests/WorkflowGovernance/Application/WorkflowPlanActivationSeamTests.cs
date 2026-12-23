namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Domain.ProposalContent;
using StateLandGovernance.WorkflowGovernance.Domain.Screening;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories;

/// <summary>
/// Workflow unblock step 2. The plan the real planner writes must satisfy the activation checks in
/// WorkflowExecutionService that bind a plan to the exact screening assessment it came from. No
/// InputBindingsJson is hand-built anywhere in this file: every plan is produced by the planner
/// itself. All fixtures are explicitly synthetic and never reach a runtime database.
/// </summary>
public sealed class WorkflowPlanActivationSeamTests
{
    private const string MissingAssessmentGate = "A current finalized C4 assessment and both completeness gates are required.";
    private const string FingerprintChanged = "Screening inputs changed after plan generation.";
    private const string AssessmentDiffers = "The current C4 assessment differs from the exact assessment used for planning.";

    private sealed class Seam
    {
        public readonly Guid Actor = Guid.NewGuid();
        public readonly InMemoryLeaseCaseRepository Cases = new();
        public readonly InMemoryDocumentAnalysisRepository Analyses = new();
        public readonly InMemoryGovernedDocumentRepository Documents = new();
        public readonly ProjectWorkflowExecutionSliceTests.PlanStore Plans = new();
        public readonly ProjectWorkflowExecutionSliceTests.ExecutionStore Executions = new();
        public readonly ProjectWorkflowExecutionSliceTests.Readiness Screening = new();
        public readonly ProjectWorkflowExecutionSliceTests.Unit Unit = new();
        public readonly StateLandGovernance.WorkflowGovernance.Domain.LeaseCases.LeaseCase Case;
        public readonly Guid SnapshotId;
        public readonly WorkflowPlanningService Planner;
        public readonly WorkflowExecutionService Executor;
        public readonly VerifiedAuthorityContext Authority;

        public Seam(bool finalizedAssessment = true)
        {
            var f = ScreeningOrchestrationTests.CreateCaseWithVerifiedSnapshot(actorId: Actor);
            Case = f.LeaseCase; SnapshotId = f.Snapshot.Id.Value;
            Cases.AddAsync(Case).GetAwaiter().GetResult();
            Analyses.AddAsync(f.Analysis).GetAwaiter().GetResult();
            Documents.AddAsync(f.Document).GetAwaiter().GetResult();
            var now = DateTime.UtcNow;
            Authority = new(Actor, ["ProposalReviewer", "WorkflowPlanner", "WorkflowPlanApprover", "WorkflowExecutor",
                "WorkflowPlanSuperseder"], "LeaseCase", Case.Id.Value.ToString("D"), now.AddHours(-1), now.AddSeconds(-1), now.AddHours(1));

            // A confirmed, complete proposal assessment: the planner's own completeness gate.
            var templateId = new ProposalTemplateId("TEST-TEMPLATE");
            var requirement = new ProposalContentRequirement(new("TEST-CONTENT"), ProposalRequirementKind.Section,
                "Test proposal content", true, templateId, "1", "TEST ONLY", 1);
            var template = new ProposalTemplate(templateId, "1", "Test template", "TEST ONLY",
                ProposalTemplateStatus.Active, [requirement]);
            var source = new ProposalSourceBinding(Case.Id, f.Document.Id, f.Document.ActiveVersionId,
                f.Document.Versions.Single().Checksum, templateId, "1", now);
            var proposal = new ProposalContentCompletenessResult(new(Guid.NewGuid()), Case.Id, source,
                template.CreateSnapshot(), ProposalContentCompletenessOutcome.Complete, [requirement], [], [], [], [], []);
            Case.RecordProposalContentAssessment(proposal);
            Case.ConfirmProposalContentAssessment(proposal.Id, Authority.ToDomain(), Actor, now, "TEST confirmation");
            Case.RecordScreeningResult(new(Guid.NewGuid(), Case.Id, SnapshotId, ScreeningOutcome.Advisory, "TEST ONLY", now));

            Plans.Policies.Add(new("TEST-ONLY-ROUTING", "1", "TEST fixture - not an approved runtime policy", Actor,
                now.AddHours(-1), now.AddHours(1), new Dictionary<string, string> { ["SurveyPlan.PlanNumber"] = "SP-2026-9901" },
                ["TEST_A", "TEST_B"], true, 10, 8, 5, "TestReviewer", "TestDS", "TestLC", ["TEST evidence"]));

            Screening.Value = State(finalizedAssessment ? Guid.NewGuid() : null, "TEST_INPUT_FINGERPRINT");
            Planner = new(Cases, Analyses, Documents, Plans, Unit, TimeProvider.System, null, Screening);
            Executor = new(Cases, Executions, Plans, Screening, Documents, Unit, TimeProvider.System);
        }

        public CaseScreeningState State(Guid? assessmentId, string fingerprint) => assessmentId is null
            ? new(Case.Id.Value, Case.Revision, SnapshotId, null, "ReadyForScreening", false, [], null, IsDevelopmentSpatialMock: true)
            : new(Case.Id.Value, Case.Revision, SnapshotId, null, "Assessed", true, [],
                new("c3-c4-v1", Case.Id.Value, SnapshotId, null, fingerprint, "TEST_POLICY",
                    JsonSerializer.SerializeToElement(new { assessmentId = assessmentId.Value }),
                    SourceBindingsJson: JsonSerializer.Serialize(new { spatialProvenance = new { version = "MOCK_SPATIAL_TEST_V1", provinces = new[] { "TEST_P1" } } })),
                IsDevelopmentSpatialMock: true);

        public async Task<WorkflowPlanDto> GenerateAndApproveAsync()
        {
            await Planner.GenerateAsync(Case.Id.Value, new(SnapshotId, Case.Revision, null, null, null), Authority, default);
            await Planner.ApproveAsync(Case.Id.Value, Case.ActiveWorkflowPlan!.Id.Value,
                new(SnapshotId, Case.Revision, Case.ActiveWorkflowPlan.Revision), Authority, default);
            return Plans.Rows.Single(r => r.Id == Case.ActiveWorkflowPlan!.Id.Value);
        }

        public async Task<string> StartAsync()
        {
            try
            {
                await Executor.StartAsync(Case.Id.Value, new(Case.ActiveWorkflowPlan!.Id.Value,
                    Case.ActiveWorkflowPlan.Revision, Case.Revision), Authority, default);
                return "";
            }
            catch (InvalidOperationException ex) { return ex.Message; }
        }
    }

    [Fact]
    public async Task PlannerWritesTheExactScreeningBindingActivationRequires()
    {
        var seam = new Seam();
        var plan = await seam.GenerateAndApproveAsync();

        Assert.False(string.IsNullOrWhiteSpace(plan.InputBindingsJson));
        using var bound = JsonDocument.Parse(plan.InputBindingsJson!);
        var stored = seam.Screening.Value.LatestAssessment!;

        Assert.True(bound.RootElement.TryGetProperty("inputFingerprint", out var fingerprint));
        Assert.Equal(stored.InputFingerprint, fingerprint.GetString());
        Assert.True(bound.RootElement.TryGetProperty("assessment", out var assessment));
        Assert.Equal(stored.Assessment.GetProperty("assessmentId").GetGuid(),
            assessment.GetProperty("assessmentId").GetGuid());
        Assert.Equal("Assessed", assessment.GetProperty("status").GetString());
        // The pre-existing bindings are untouched.
        Assert.Equal(seam.SnapshotId, bound.RootElement.GetProperty("snapshotId").GetGuid());
        Assert.True(bound.RootElement.TryGetProperty("policy", out _));
    }

    [Fact]
    public async Task ActivationAcceptsThePlannerOutputWithoutAnySeamComplaint()
    {
        var seam = new Seam();
        await seam.GenerateAndApproveAsync();

        var message = await seam.StartAsync();

        Assert.DoesNotContain(FingerprintChanged, message);
        Assert.DoesNotContain(AssessmentDiffers, message);
        Assert.DoesNotContain("The approved plan has missing or stale input bindings.", message);
        Assert.DoesNotContain("The approved routing policy binding is", message);
    }

    [Fact]
    public async Task WithoutAFinalizedAssessmentNothingIsInventedAndTheExistingGateStillStops()
    {
        var seam = new Seam(finalizedAssessment: false);
        var plan = await seam.GenerateAndApproveAsync();

        using var bound = JsonDocument.Parse(plan.InputBindingsJson!);
        Assert.False(bound.RootElement.TryGetProperty("inputFingerprint", out _));
        Assert.False(bound.RootElement.TryGetProperty("assessment", out _));
        // A plan must never carry a screening claim it does not have: the absence of these keys is
        // the recorded state, and the existing activation gate is what stops the workflow.
        Assert.DoesNotContain("screening", plan.InputBindingsJson!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("proposalCompleteness", plan.InputBindingsJson!);

        Assert.Contains(MissingAssessmentGate, await seam.StartAsync());
    }

    [Fact]
    public async Task AnAssessmentReplacedAfterGenerationIsRejectedAsStale()
    {
        var seam = new Seam();
        await seam.GenerateAndApproveAsync();

        // A later screening run produces a different assessment and a different input fingerprint.
        seam.Screening.Value = seam.State(Guid.NewGuid(), "DIFFERENT_INPUT_FINGERPRINT");

        var message = await seam.StartAsync();
        Assert.Contains(FingerprintChanged, message);
        Assert.Contains(AssessmentDiffers, message);
    }

    [Fact]
    public async Task AReplacedFingerprintAloneIsEnoughToBlockActivation()
    {
        var seam = new Seam();
        await seam.GenerateAndApproveAsync();
        var sameAssessment = seam.Screening.Value.LatestAssessment!.Assessment.GetProperty("assessmentId").GetGuid();

        seam.Screening.Value = seam.State(sameAssessment, "DIFFERENT_INPUT_FINGERPRINT");

        var message = await seam.StartAsync();
        Assert.Contains(FingerprintChanged, message);
        Assert.DoesNotContain(AssessmentDiffers, message);
    }
}
