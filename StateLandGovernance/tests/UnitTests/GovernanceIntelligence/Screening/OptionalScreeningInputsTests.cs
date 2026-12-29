using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using StateLandGovernance.GovernanceIntelligence.Application.DTOs;
using StateLandGovernance.GovernanceIntelligence.Application.Interfaces;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Commands;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Fixtures;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Interfaces;
using StateLandGovernance.GovernanceIntelligence.Domain.Services;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Repositories;
using Xunit;

namespace StateLandGovernance.UnitTests.GovernanceIntelligence.Screening;

public class OptionalScreeningInputsTests
{
    private static GovernanceScreeningCaseInputDto Input() =>
        C4DevelopmentCaseFixtureProvider.GetEcoTourismResortFixture() with
        {
            FullInputFingerprint = new string('a', 64), EffectivePolicyVersion = "TEST-1",
            EvidenceVersion = "TEST-EVIDENCE-1", IsDevelopmentSpatialMock = true, VerifiedLegalDisputeFlag = true
        };

    private static async Task<(ConsolidatedGovernanceScreeningResultDto Result, Guid RunId)> Screen(GovernanceScreeningCaseInputDto input)
    {
        var early = new RecordingEarlyStore();
        var handler = new OrchestrateGovernanceScreeningCommandHandler(new RegulatoryComplianceEngine(),
            new InMemoryRegulatoryRuleProvider(), new GovernanceConflictEngine(), new EarlyGovernanceScreeningEngine(),
            new InMemoryGovernanceEvaluationStore(new InMemoryGovernanceAuditRepository()), new InMemoryConsolidatedGovernanceScreeningStore(),
            earlyScreeningStore: early, approvedPolicy: new AllNpdRules());
        return (await handler.HandleAsync(new(input)), early.RunId);
    }

    private static string Status(ConsolidatedGovernanceScreeningResultDto result, string rule) =>
        result.ConsolidatedFindings.Single(f => f.ItemName == rule).Status;

    [Fact]
    public async Task Supplied_values_reach_the_rules_that_read_them()
    {
        var without = (await Screen(Input())).Result;
        var with = (await Screen(Input() with
        {
            LandType = "State land", AllocationDetails = "Confirmed parcel, agricultural use",
            PolicyAlignmentExplanation = "Verified project purpose"
        })).Result;

        Assert.Equal("InsufficientInformation", Status(without, "NPD-LAND-001"));
        Assert.Equal("Compliant", Status(with, "NPD-LAND-001"));
        Assert.Equal("InsufficientInformation", Status(without, "NPD-RAT-001"));
        Assert.NotEqual("InsufficientInformation", Status(with, "NPD-RAT-001"));
        // An explanation alone is not a policy declaration.
        Assert.Equal("InsufficientInformation", Status(with, "NPD-POL-001"));
    }

    [Fact]
    public async Task A_referral_carries_the_supplied_workflow_execution_id()
    {
        var executionId = Guid.NewGuid();

        Assert.Equal(executionId, (await Screen(Input() with { WorkflowRunId = executionId })).RunId);
        Assert.NotEqual(Guid.Empty, (await Screen(Input())).RunId);
    }

    [Fact]
    public void Inputs_that_are_not_supplied_leave_the_snapshot_hash_contract_unchanged()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(Input(), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        foreach (var name in new[] { "landType", "allocationDetails", "policyAlignmentExplanation", "locationDescription", "workflowRunId" })
            Assert.DoesNotContain($"\"{name}\"", json);
    }

    private sealed class AllNpdRules : IApprovedScreeningPolicySource
    {
        public Task<ApprovedScreeningPolicy?> ReadAsync(DateTime at, CancellationToken ct) =>
            Task.FromResult<ApprovedScreeningPolicy?>(new("EXPLICIT TEST ONLY", "TEST-1", NpdRuleCatalogue.GetDefaultRuleDefinitions().ToList()));
    }

    private sealed class RecordingEarlyStore : IEarlyGovernanceScreeningStore
    {
        public Guid RunId;
        public Task AddAssessmentAsync(Guid assessmentId, Guid workflowRunId, DateTimeOffset createdAtUtc,
            EarlyGovernanceScreeningResultDto result, EarlyGovernanceReferralIntentDto? referral, CancellationToken cancellationToken = default)
        {
            RunId = referral?.WorkflowRunId ?? workflowRunId;
            return Task.CompletedTask;
        }
        public Task AddAsync(Guid a, DateTimeOffset c, EarlyGovernanceScreeningResultDto r, CancellationToken t = default) => throw new NotSupportedException();
        public Task<StoredEarlyGovernanceScreeningDto?> GetByIdAsync(Guid a, CancellationToken t = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<StoredEarlyGovernanceScreeningDto>> GetAssessmentHistoryByCaseIdAsync(string c, int l, CancellationToken t = default) => throw new NotSupportedException();
        public Task<StoredEarlyGovernanceReferralDto?> GetReferralByIdAsync(Guid r, CancellationToken t = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<StoredEarlyGovernanceReferralDto>> GetReferralHistoryByCaseIdAsync(string c, int l, CancellationToken t = default) => throw new NotSupportedException();
        public Task<bool> TryBeginReferralDeliveryAsync(Guid r, int e, DateTimeOffset a, CancellationToken t = default) => throw new NotSupportedException();
        public Task MarkReferralDeliveryFailedAsync(Guid r, int c, string f, CancellationToken t = default) => throw new NotSupportedException();
        public Task MarkReferralAcknowledgedAsync(Guid r, int c, DateTimeOffset a, string p, CancellationToken t = default) => throw new NotSupportedException();
    }
}
