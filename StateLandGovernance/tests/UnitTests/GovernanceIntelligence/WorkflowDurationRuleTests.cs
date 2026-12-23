using System.Text.Json;
using StateLandGovernance.GovernanceIntelligence.Application.Projections;
using StateLandGovernance.GovernanceIntelligence.Application.WorkflowAnomaly;
using Xunit;

namespace StateLandGovernance.UnitTests.GovernanceIntelligence;

/// <summary>Whole-case duration rule: more than 60 days or fewer than 14 days is advisory-flagged, separately from the frozen model.</summary>
public sealed class WorkflowDurationRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 6, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0.0, "UnderMinimum", true)]
    [InlineData(13.999, "UnderMinimum", true)]
    [InlineData(14.0, "WithinRange", false)]
    [InlineData(30.0, "WithinRange", false)]
    [InlineData(60.0, "WithinRange", false)]
    [InlineData(60.001, "OverLimit", true)]
    [InlineData(94.5, "OverLimit", true)]
    public void Limits_AreStrict_AtFourteenAndSixtyDays(double days, string outcome, bool triggered)
    {
        var result = WorkflowDurationRule.Evaluate(days);

        Assert.Equal(outcome, result.Outcome);
        Assert.Equal(triggered, result.Triggered);
        Assert.Equal(WorkflowDurationRule.Version, result.RuleVersion);
        Assert.Equal(14.0, result.MinimumDays);
        Assert.Equal(60.0, result.MaximumDays);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Evaluate_RejectsInvalidDurations(double days) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkflowDurationRule.Evaluate(days));

    [Fact]
    public void Explanation_IsAdvisoryAndNeverClaimsMisconduct()
    {
        foreach (var days in new[] { 3.0, 90.0 })
        {
            var text = WorkflowDurationRule.Evaluate(days).Explanation;
            Assert.Contains("not a finding of misconduct", text);
        }

        Assert.DoesNotContain("misconduct", WorkflowDurationRule.Evaluate(30.0).Explanation);
    }

    [Fact]
    public void Assessment_RuleTriggersWithoutChangingTheStrictModelFlag()
    {
        // Model score is below the frozen threshold (not flagged) but the case took 74 days.
        var assessment = Build(score: 0.40, flagged: false, elapsedDays: 74.0);

        Assert.False(assessment.Flagged);
        Assert.Equal("OverLimit", assessment.DurationRule.Outcome);
        Assert.True(assessment.ReviewRecommended);
    }

    [Fact]
    public void Assessment_ModelFlagStillRecommendsReviewWhenDurationIsNormal()
    {
        var assessment = Build(score: 0.70, flagged: true, elapsedDays: 30.0);

        Assert.True(assessment.Flagged);
        Assert.False(assessment.DurationRule.Triggered);
        Assert.True(assessment.ReviewRecommended);
    }

    [Fact]
    public void Assessment_NeitherSignalMeansNoReviewRecommendation()
    {
        var assessment = Build(score: 0.40, flagged: false, elapsedDays: 30.0);

        Assert.False(assessment.ReviewRecommended);
        Assert.Equal("WithinRange", assessment.DurationRule.Outcome);
    }

    [Fact]
    public void Assessment_ModelFlagInvariantIsUnchanged()
    {
        // Flagged must still equal the strict score comparison; the duration rule cannot be folded into it.
        Assert.Throws<ArgumentException>(() => Build(score: 0.40, flagged: true, elapsedDays: 74.0));
    }

    [Fact]
    public void Prediction_ExposesTheRuleAndSerializesIt()
    {
        var features = new WorkflowFeatureValues(12, 8.0, 24.0, 6.0, 9, 2, 4, 3, 5);
        var prediction = new WorkflowAnomalyPrediction("CASE-1", "workflow_anomaly_model_v1", 0.40, 0.5743688923115832, false, features, "Advisory only.");

        Assert.Equal("UnderMinimum", prediction.DurationRule.Outcome);
        Assert.True(prediction.ReviewRecommended);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(prediction, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var rule = json.RootElement.GetProperty("durationRule");
        Assert.Equal("UnderMinimum", rule.GetProperty("outcome").GetString());
        Assert.True(rule.GetProperty("triggered").GetBoolean());
        Assert.True(json.RootElement.GetProperty("reviewRecommended").GetBoolean());
        Assert.False(json.RootElement.GetProperty("flagged").GetBoolean());
    }

    private static WorkflowAnomalyAssessment Build(double score, bool flagged, double elapsedDays) =>
        new(
            assessmentId: Guid.NewGuid(),
            workflowRunId: Guid.NewGuid(),
            caseId: "SLG-CASE-DURATION-RULE",
            workflowProjectionId: Guid.NewGuid(),
            modelVersion: WorkflowAnomalyAssessment.FrozenModelVersionV1,
            modelArtifactSha256: WorkflowAnomalyAssessment.FrozenModelArtifactSha256V1,
            anomalyScore: score,
            threshold: WorkflowAnomalyAssessment.FrozenThresholdV1,
            flagged: flagged,
            eventCount: 12,
            elapsedDays: elapsedDays,
            maxGapHours: 48.0,
            meanGapHours: 12.0,
            uniqueActivities: 9,
            repeatedActivityCount: 2,
            resourceHandoffs: 4,
            institutionSwitches: 3,
            distinctResources: 5,
            advisoryNote: "Advisory anomaly indicator only. Human review recommended.",
            inputSha256: new string('c', 64),
            provenance: GovernanceInputProvenance.CreatePp1Fixture(
                sourceSystem: "Component3.SyntheticFixture",
                sourceRecordId: "DURATION-RULE-TEST",
                sourceRecordVersion: "PP1-2026-10-v1",
                sourceObservedAtUtc: Now,
                syntheticSeedId: "DURATION-RULE-SEED",
                generatedAtUtc: Now),
            assessedAtUtc: Now);
}
