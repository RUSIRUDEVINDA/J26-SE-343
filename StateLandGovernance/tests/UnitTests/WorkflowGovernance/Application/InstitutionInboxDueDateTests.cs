using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.DocumentAnalysis;
using StateLandGovernance.WorkflowGovernance.Domain.Documents;
using StateLandGovernance.WorkflowGovernance.Domain.LeaseCases;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowPlanning;
using Xunit;

namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

/// <summary>D11: the inbox shows lease period, purpose and a due date. The due date is a development assumption, pending owner confirmation.</summary>
public sealed class InstitutionInboxDueDateTests
{
    private static readonly DateTime Now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);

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

    private static InboxExecutionRow Row(int? targetDays)
    {
        var caseId = new LeaseCaseId(Guid.NewGuid()); var started = Now.AddHours(-30);
        var stage = new WorkflowStageId(Guid.NewGuid());
        var definitions = new[] {
            new WorkflowStageDefinition(stage, new WorkflowStageCode("SURVEY"), new InstitutionCode("SURVEY_DEPARTMENT"), WorkflowStageType.Review, "C",
                new RoutingReasonCode("R"), "Base chain.", targetDays, false, Array.Empty<WorkflowStageId>()),
            new WorkflowStageDefinition(new WorkflowStageId(Guid.NewGuid()), new WorkflowStageCode("FINAL"), new InstitutionCode("FINAL_OFFICE"),
                WorkflowStageType.FinalDecision, "C", new RoutingReasonCode("R"), "Final.", null, true, [stage]) };
        var definition = new WorkflowExecutionDefinition(new WorkflowPlanId(Guid.NewGuid()), 1, caseId, new WorkflowRuleSetReference("RS", "1"), started.AddDays(-1), started, definitions);
        return new(caseId.Value, "A-1", Guid.Empty, new WorkflowExecution(new WorkflowExecutionId(Guid.NewGuid()), definition, started));
    }

    [Fact]
    public async Task DueDate_IsNotSet_WhenTheStepHasNoConfiguredDays_AndNothingIsInvented()
    {
        var item = Assert.Single(await new WorkflowInboxService(new Reader(Row(null)), new NoFacts()).ListAsync(["SURVEY"], null, Now, default));
        Assert.Null(item.DueDateUtc);
        Assert.Equal(WorkflowInboxService.DueDateNotSet, item.DueDateBasis);
    }

    [Fact]
    public async Task DueDate_IsTheStageStartPlusTheConfiguredDays_AndSaysItIsDerived()
    {
        var row = Row(5);
        var item = Assert.Single(await new WorkflowInboxService(new Reader(row), new NoFacts()).ListAsync(["SURVEY"], null, Now, default));
        Assert.Equal(item.WaitingSinceUtc.AddDays(5), item.DueDateUtc);
        Assert.Equal(row.Execution.StartedAt.AddDays(5), item.DueDateUtc);   // not started yet, so the clock starts with the execution
        Assert.Contains("development assumption", item.DueDateBasis);
    }

    [Fact]
    public async Task LeasePeriodAndPurpose_AreNull_WhenNoVerifiedFactExists_NeverGuessed()
    {
        var item = Assert.Single(await new WorkflowInboxService(new Reader(Row(5)), new NoFacts()).ListAsync(["SURVEY"], null, Now, default));
        Assert.Null(item.LeasePeriod);
        Assert.Null(item.Purpose);
    }
}
