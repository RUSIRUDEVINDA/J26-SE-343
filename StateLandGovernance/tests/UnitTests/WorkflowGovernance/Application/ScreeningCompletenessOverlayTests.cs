namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using Microsoft.Extensions.DependencyInjection;
using StateLandGovernance.WorkflowGovernance.Application;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.ProposalContent;
using StateLandGovernance.WorkflowGovernance.Domain.Screening;
using StateLandGovernance.WorkflowGovernance.Infrastructure;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories;

/// <summary>
/// Screening readiness must apply the same officer-accepted correction overlay that workflow
/// planning applies, so the two gates can never disagree about the same case. The shared
/// definition is AcceptedCorrectionResolution.SatisfiesCompletenessGate; these tests pin both the
/// definition itself and the two callers. Every fixture is explicitly synthetic.
/// </summary>
public sealed class ScreeningCompletenessOverlayTests
{
    private const string ScreeningGate = "A current, explicitly confirmed complete proposal-content assessment is required.";
    private const string PlanningGate = "C3 proposal content completeness must be complete and confirmed.";
    private const string SectionId = "TEST-CORRECTED-SECTION";

    private sealed class FixedTemplateProvider(ProposalTemplate template) : IProposalTemplateProvider
    {
        public Task<ProposalTemplate?> GetTemplateAsync(ProposalTemplateId id, string version, CancellationToken ct = default)
            => Task.FromResult<ProposalTemplate?>(id.Value == template.Id.Value && version == template.Version ? template : null);
    }

    /// <summary>
    /// A case whose confirmed proposal assessment still carries one review-required mandatory
    /// requirement, i.e. exactly the state an applicant correction is meant to resolve.
    /// </summary>
    private sealed class Fixture
    {
        public readonly Guid Actor = Guid.NewGuid();
        public readonly InMemoryLeaseCaseRepository Cases = new();
        public readonly InMemoryDocumentAnalysisRepository Analyses = new();
        public readonly InMemoryGovernedDocumentRepository Documents = new();
        public readonly InMemoryCorrectionRepository Corrections = new();
        public readonly ProposalTemplate Template;
        public readonly StateLandGovernance.WorkflowGovernance.Domain.LeaseCases.LeaseCase Case;
        public readonly Guid SnapshotId;
        public readonly VerifiedAuthorityContext Authority;

        /// <summary>
        /// Officer confirmation records a new immutable assessment, so the gate must be asked about
        /// the latest recorded one - exactly what CaseScreeningService and the planner both read.
        /// </summary>
        public ProposalContentCompletenessResult Assessment => Case.GetLatestRecordedProposalContentAssessment()!;

        public Fixture(bool confirmed = true)
        {
            var f = ScreeningOrchestrationTests.CreateCaseWithVerifiedSnapshot(actorId: Actor);
            Case = f.LeaseCase; SnapshotId = f.Snapshot.Id.Value;
            Cases.AddAsync(Case).GetAwaiter().GetResult();
            Analyses.AddAsync(f.Analysis).GetAwaiter().GetResult();
            Documents.AddAsync(f.Document).GetAwaiter().GetResult();
            var now = DateTime.UtcNow;
            Authority = new(Actor, ["ProposalReviewer", "WorkflowPlanner"], "LeaseCase",
                Case.Id.Value.ToString("D"), now.AddHours(-1), now.AddSeconds(-1), now.AddHours(1));

            var templateId = new ProposalTemplateId("TEST-OVERLAY-TEMPLATE");
            var reviewRequired = new ProposalContentRequirement(new(SectionId), ProposalRequirementKind.Section,
                "Test corrected section", true, templateId, "1", "TEST ONLY", 1);
            Template = new(templateId, "1", "Test template", "TEST ONLY", ProposalTemplateStatus.Active, [reviewRequired]);
            var source = new ProposalSourceBinding(Case.Id, f.Document.Id, f.Document.ActiveVersionId,
                f.Document.Versions.Single().Checksum, templateId, "1", now);
            var assessment = new ProposalContentCompletenessResult(new(Guid.NewGuid()), Case.Id, source,
                Template.CreateSnapshot(), ProposalContentCompletenessOutcome.HumanReviewRequired,
                [], [], [reviewRequired], [], [], []);
            Case.RecordProposalContentAssessment(assessment);
            if (confirmed)
                Case.ConfirmProposalContentAssessment(assessment.Id, Authority.ToDomain(), Actor, now, "TEST confirmation");
            Case.RecordScreeningResult(new(Guid.NewGuid(), Case.Id, SnapshotId, ScreeningOutcome.Advisory, "TEST ONLY", now));
        }

        public void AddCorrection(string status, string sectionId = SectionId) =>
            Corrections.SaveAsync(new CorrectionRecord
            {
                Id = Guid.NewGuid(), LeaseCaseId = Case.Id.Value, Purpose = "Correction",
                RequiredAction = "ReviseProposal", Status = status, SectionId = sectionId,
                FriendlyItemName = "Test corrected section", Issue = "TEST ONLY"
            }).GetAwaiter().GetResult();

        /// <summary>The real CaseScreeningService over these same repositories.</summary>
        public CaseScreeningService Screening()
        {
            var services = new ServiceCollection();
            services.AddWorkflowGovernanceApplication();
            services.AddWorkflowGovernanceInfrastructure(true);
            services.AddSingleton<StateLandGovernance.WorkflowGovernance.Application.Interfaces.ILeaseCaseRepository>(Cases);
            services.AddSingleton<StateLandGovernance.WorkflowGovernance.Application.Interfaces.IDocumentAnalysisRepository>(Analyses);
            services.AddSingleton<StateLandGovernance.WorkflowGovernance.Application.Interfaces.IGovernedDocumentRepository>(Documents);
            services.AddSingleton<ICorrectionRepository>(Corrections);
            services.AddSingleton<IProposalTemplateProvider>(new FixedTemplateProvider(Template));
            return services.BuildServiceProvider().GetRequiredService<CaseScreeningService>();
        }
    }

    private static IReadOnlySet<string> Accepted(params string[] ids) =>
        ids.ToHashSet(StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void TheSharedGateResolvesOnlyTheSectionsAnOfficerAccepted()
    {
        var f = new Fixture();
        Assert.False(AcceptedCorrectionResolution.SatisfiesCompletenessGate(f.Assessment, Accepted()));
        Assert.False(AcceptedCorrectionResolution.SatisfiesCompletenessGate(f.Assessment, Accepted("TEST-SOME-OTHER-SECTION")));
        Assert.True(AcceptedCorrectionResolution.SatisfiesCompletenessGate(f.Assessment, Accepted(SectionId)));
    }

    [Fact]
    public void TheSharedGateStillRequiresOfficerConfirmation()
    {
        // The overlay resolves requirements; it must never stand in for the officer's confirmation.
        var unconfirmed = new Fixture(confirmed: false);
        Assert.False(unconfirmed.Assessment.IsConfirmed);
        Assert.False(AcceptedCorrectionResolution.SatisfiesCompletenessGate(unconfirmed.Assessment, Accepted(SectionId)));
    }

    [Fact]
    public async Task ScreeningReadinessStillBlocksWhenNoCorrectionWasAccepted()
    {
        var f = new Fixture();
        var state = await f.Screening().GetAsync(f.Case.Id.Value, null, null, default);
        Assert.Contains(ScreeningGate, state.MissingInputs);
    }

    [Fact]
    public async Task ScreeningReadinessHonoursAnAcceptedCorrectionForEveryRemainingRequirement()
    {
        var f = new Fixture();
        f.AddCorrection("AcceptedAwaitingReassessment");
        var state = await f.Screening().GetAsync(f.Case.Id.Value, null, null, default);
        Assert.DoesNotContain(ScreeningGate, state.MissingInputs);
    }

    [Theory]
    [InlineData("SubmittedAwaitingReview")]
    [InlineData("Open")]
    [InlineData("RejectedNeedsRevision")]
    public async Task ScreeningReadinessIgnoresACorrectionAnOfficerHasNotAccepted(string status)
    {
        var f = new Fixture();
        f.AddCorrection(status);
        var state = await f.Screening().GetAsync(f.Case.Id.Value, null, null, default);
        Assert.Contains(ScreeningGate, state.MissingInputs);
    }

    [Fact]
    public async Task ScreeningReadinessIgnoresAnAcceptedCorrectionForADifferentSection()
    {
        var f = new Fixture();
        f.AddCorrection("AcceptedAwaitingReassessment", "TEST-SOME-OTHER-SECTION");
        var state = await f.Screening().GetAsync(f.Case.Id.Value, null, null, default);
        Assert.Contains(ScreeningGate, state.MissingInputs);
    }

    [Fact]
    public async Task PlanningAndScreeningNowAgreeOnTheSameCase()
    {
        // The asymmetry this change removes: the planner honoured the overlay and screening did not,
        // so one gate passed while the other blocked on identical evidence.
        var f = new Fixture();
        f.AddCorrection("AcceptedAwaitingReassessment");

        var state = await f.Screening().GetAsync(f.Case.Id.Value, null, null, default);
        Assert.DoesNotContain(ScreeningGate, state.MissingInputs);

        var plans = new ProjectWorkflowExecutionSliceTests.PlanStore();
        var planner = new WorkflowPlanningService(f.Cases, f.Analyses, f.Documents, plans,
            new ProjectWorkflowExecutionSliceTests.Unit(), TimeProvider.System, f.Corrections, null);
        var plan = await planner.GetAsync(f.Case.Id.Value, f.Authority, default);
        Assert.DoesNotContain(PlanningGate, plan.MissingInputs);
    }
}
