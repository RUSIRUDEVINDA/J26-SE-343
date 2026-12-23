using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.Authority;
using StateLandGovernance.WorkflowGovernance.Domain.DocumentAnalysis;
using StateLandGovernance.WorkflowGovernance.Domain.Documents;
using StateLandGovernance.WorkflowGovernance.Domain.LeaseCases;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowPlanning;
using Xunit;

namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

public sealed class InstitutionInboxTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private sealed class Reader(params InboxExecutionRow[] rows) : IWorkflowInboxReader
    {
        public Task<IReadOnlyList<InboxExecutionRow>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<InboxExecutionRow>>(rows);
    }

    private sealed class NoFacts : IDocumentAnalysisRepository
    {
        public Task<DocumentAnalysis?> GetByIdAsync(DocumentAnalysisId id, CancellationToken cancellationToken = default) => Task.FromResult<DocumentAnalysis?>(null);
        public Task<DocumentAnalysis?> GetByDocumentVersionIdAsync(DocumentVersionId documentVersionId, CancellationToken cancellationToken = default) => Task.FromResult<DocumentAnalysis?>(null);
        public Task AddAsync(DocumentAnalysis documentAnalysis, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    /// <summary>A real execution with one stage per given institution (all independent, so each starts Ready).</summary>
    private static InboxExecutionRow Row(string reference, params (string Institution, string Reason, bool Decide)[] stages)
    {
        var caseId = new LeaseCaseId(Guid.NewGuid());
        var plan = new WorkflowPlanId(Guid.NewGuid());
        var started = Now.AddHours(-30);
        var ids = stages.Select(_ => new WorkflowStageId(Guid.NewGuid())).ToArray();
        var definitions = stages.Select((s, i) => new WorkflowStageDefinition(ids[i], new WorkflowStageCode("STAGE_" + i),
            new InstitutionCode(s.Institution), WorkflowStageType.Review, "C", new RoutingReasonCode("R"), s.Reason, null, false,
            Array.Empty<WorkflowStageId>())).ToArray();
        // The domain requires a final decision stage; it depends on every other stage, so it stays Blocked and never reaches an inbox.
        var final = new WorkflowStageDefinition(new WorkflowStageId(Guid.NewGuid()), new WorkflowStageCode("FINAL"), new InstitutionCode("FINAL_OFFICE"),
            WorkflowStageType.FinalDecision, "C", new RoutingReasonCode("R"), "Final.", null, true, ids);
        var definition = new WorkflowExecutionDefinition(plan, 1, caseId, new WorkflowRuleSetReference("RS", "1"), started.AddDays(-1), started,
            definitions.Append(final).ToArray());
        var execution = new WorkflowExecution(new WorkflowExecutionId(Guid.NewGuid()), definition, started);
        for (var i = 0; i < stages.Length; i++)
        {
            if (!stages[i].Decide) continue;
            var officer = Guid.NewGuid();
            var auth = new VerifiedInstitutionalAuthoritySnapshot(officer, new InstitutionCode(stages[i].Institution), new[] { "C" },
                new AuthorityScope(AuthorityScopeKind.LeaseCase, caseId.Value.ToString("D")), started.AddDays(-1), started, started.AddDays(60));
            execution.StartStage(ids[i], officer, Now.AddHours(-10), auth);
            execution.RecordStageDecision(new WorkflowStageDecisionId(Guid.NewGuid()), ids[i], WorkflowStageDecisionOutcome.Approved, "ok", null,
                officer, Now.AddHours(-9), auth);
        }
        return new(caseId.Value, reference, Guid.Empty, execution);
    }

    private static WorkflowInboxService Service(params InboxExecutionRow[] rows) => new(new Reader(rows), new NoFacts());

    [Fact]
    public async Task Inbox_ShowsOnlyTheCallersOwnInstitutionStages()
    {
        var service = Service(Row("A-1", ("SURVEY_DEPARTMENT", "Base chain.", false), ("VALUATION_DEPARTMENT", "Base chain.", false), ("LCGD", "Base chain.", false)));
        var survey = await service.ListAsync(["SURVEY_DEPARTMENT"], null, Now, default);
        var item = Assert.Single(survey);
        Assert.Equal("SURVEY_DEPARTMENT", item.Institution);
        Assert.Equal("A-1", item.CaseReference);
        Assert.DoesNotContain(survey, i => i.Institution is "VALUATION_DEPARTMENT" or "LCGD");
    }

    [Fact]
    public async Task Inbox_AnInstitutionWithNoStagesSeesNothing_AndAnEmptyClaimSeesNothing()
    {
        var service = Service(Row("A-1", ("SURVEY_DEPARTMENT", "Base chain.", false)));
        Assert.Empty(await service.ListAsync(["MINISTRY_OF_LANDS"], null, Now, default));
        Assert.Empty(await service.ListAsync([], null, Now, default));
        Assert.Empty(await service.ListAsync([" "], null, Now, default));
    }

    [Fact]
    public async Task Inbox_MatchesThroughTheAliasMap_ForCommissionerToLcgd()
    {
        var service = Service(Row("A-1", ("LCGD", "Base chain.", false), ("SURVEY_DEPARTMENT", "Base chain.", false)));
        var items = await service.ListAsync(["COMMISSIONER"], null, Now, default);
        Assert.Equal("LCGD", Assert.Single(items).Institution);
    }

    [Fact]
    public async Task Inbox_SplitsWaitingFromDecided_AndReportsHowLongItHasWaited()
    {
        var service = Service(Row("A-1", ("SURVEY_DEPARTMENT", "Base chain.", true)), Row("A-2", ("SURVEY_DEPARTMENT", "Base chain.", false)));
        var waiting = Assert.Single(await service.ListAsync(["SURVEY"], WorkflowInboxService.Waiting, Now, default));
        Assert.Equal("A-2", waiting.CaseReference);
        Assert.Equal("Waiting", waiting.Status);
        Assert.Equal(30, waiting.WaitingHours);
        var decided = Assert.Single(await service.ListAsync(["SURVEY"], WorkflowInboxService.Decided, Now, default));
        Assert.Equal("A-1", decided.CaseReference);
        Assert.Equal("Approved", decided.Outcome);
        Assert.Equal(2, (await service.ListAsync(["SURVEY"], WorkflowInboxService.All, Now, default)).Count);
        Assert.Equal(2, (await service.ListAsync(["SURVEY"], "nonsense", Now, default)).Count);
    }

    [Fact]
    public async Task Inbox_DropsDecisionsOlderThanTheRecentWindow()
    {
        var service = Service(Row("A-1", ("SURVEY_DEPARTMENT", "Base chain.", true)));
        Assert.Single(await service.ListAsync(["SURVEY"], null, Now, default));
        Assert.Empty(await service.ListAsync(["SURVEY"], null, Now.AddDays(45), default));
    }

    [Fact]
    public async Task Inbox_ListsTheRulesThatAddedTheStage()
    {
        var service = Service(Row("A-1", ("TOURISM_DEVELOPMENT_AUTHORITY", "Added by rule TOUR-1: Tourism land. Added by rule EXT-2: Over fifty acres.", false)));
        var item = Assert.Single(await service.ListAsync(["SLTDA"], null, Now, default));
        Assert.Equal(["TOUR-1", "EXT-2"], item.RuleIds);
    }

    [Theory]
    [InlineData("COMMISSIONER", "LCGD")]
    [InlineData("commissioner", "LCGD")]
    [InlineData("SURVEY", "SURVEY_DEPARTMENT")]
    [InlineData("VALUATION", "VALUATION_DEPARTMENT")]
    [InlineData("MINISTRY", "MINISTRY_OF_LANDS")]
    [InlineData("MINISTRY_LANDS", "MINISTRY_OF_LANDS")]
    [InlineData("MINISTER", "MINISTER_OF_LANDS")]
    [InlineData("PROVINCIAL", "PROVINCIAL_LC")]
    [InlineData("INTERPROVINCIAL", "INTER_PROVINCIAL_LC")]
    [InlineData("DS", "DS")]
    [InlineData("LCGD", "LCGD")]
    [InlineData("SOME_UNKNOWN_OFFICE", "SOME_UNKNOWN_OFFICE")]
    public void Alias_ResolvesToTheStageInstitution(string claim, string expected) => Assert.Equal(expected, InstitutionAliases.Canonical(claim));

    [Fact]
    public void Alias_CoversEveryInstitutionAddedByTheRuleSet_AndEveryTargetIsAValidCode()
    {
        string[] ruleSetCodes = ["AGRARIAN_DEVELOPMENT_DEPARTMENT", "STATE_PLANTATION_BODIES", "FISHERIES_DEPARTMENT", "BOARD_OF_INVESTMENT",
            "NATIONAL_HOUSING_DEVELOPMENT_AUTHORITY", "GEOLOGICAL_SURVEY_AND_MINES_BUREAU", "SUSTAINABLE_ENERGY_AUTHORITY", "CEYLON_ELECTRICITY_BOARD",
            "SRI_LANKA_PORTS_AUTHORITY", "MAHAWELI_AUTHORITY", "ROAD_DEVELOPMENT_AUTHORITY", "SRI_LANKA_RAILWAYS",
            "NATIONAL_BUILDING_RESEARCH_ORGANISATION", "CABINET_OF_MINISTERS"];
        var targets = InstitutionAliases.Map.Values.ToHashSet();
        foreach (var code in ruleSetCodes)
        {
            Assert.Contains(code, targets);                                       // some short alias reaches it
            Assert.Equal(code, InstitutionAliases.Canonical(code));                // the full code is stable
        }
        foreach (var target in targets) _ = new InstitutionCode(target);          // every target passes the domain's own validation
        Assert.DoesNotContain(InstitutionAliases.Map, kv => kv.Key == kv.Value);  // no pointless self alias
    }

    [Fact]
    public void Alias_NeverMapsOneOfficeOntoAnother()
    {
        Assert.False(InstitutionAliases.Same("SURVEY", "VALUATION_DEPARTMENT"));
        Assert.False(InstitutionAliases.Same("", ""));
        Assert.False(InstitutionAliases.Same(null, "LCGD"));
        Assert.True(InstitutionAliases.Same("COMMISSIONER", "LCGD"));
        Assert.Equal("COMMISSIONER", InstitutionAliases.CatalogueCode("LCGD"));
        Assert.Equal("SURVEY", InstitutionAliases.CatalogueCode("SURVEY_DEPARTMENT"));
        Assert.Equal("DS", InstitutionAliases.CatalogueCode("DS"));
    }

    [Fact]
    public void Catalogue_EveryDocumentObligationIsReachableFromSomeStageInstitution()
    {
        // Each catalogue institution must correspond to an institution that appears on plan stages, or the page would never show it.
        var reachable = new[] { "DS", "LCGD", "MINISTRY_OF_LANDS", "SURVEY_DEPARTMENT", "VALUATION_DEPARTMENT" }.Select(InstitutionAliases.CatalogueCode).ToHashSet();
        foreach (var obligation in ProjectFulfillmentService.Catalogue.Where(o => o.Institution != "APPLICANT"))
            Assert.Contains(obligation.Institution, reachable.Append("PROVINCIAL_LC"));
    }

    [Fact]
    public void DevelopmentOnlyCapability_IsGrantedOnlyWhenTheLocalSignInIsOnAndTheAssignmentIsTheReviewer()
    {
        Assert.Equal(["FulfillmentConfigurator"], CaseAssignmentService.DevelopmentOnlyCapabilities(true, ["CaseWorkspaceReviewer", "FactVerifier"]));
        Assert.Empty(CaseAssignmentService.DevelopmentOnlyCapabilities(false, ["CaseWorkspaceReviewer", "FactVerifier"]));
        Assert.Empty(CaseAssignmentService.DevelopmentOnlyCapabilities(true, ["DocumentSubmitter"]));
        Assert.DoesNotContain("FulfillmentConfigurator", CaseAssignmentService.ProposalReviewCapabilities);
    }
}
