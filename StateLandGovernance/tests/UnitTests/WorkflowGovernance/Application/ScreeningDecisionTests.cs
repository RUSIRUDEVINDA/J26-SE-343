namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.Screening;
using Xunit;

/// <summary>
/// Stage 4: what C3 does with a C4 assessment. The applicability list is a development assumption, pending confirmation by
/// Mr. T. Galappaththi, Assistant Commissioner of Lands (all 24 rules apply). C4's draft Yes/Unsure sheet is not used.
/// </summary>
public sealed class ScreeningDecisionTests
{
    private static readonly Guid Assessment = Guid.Parse("a5555555-5555-4555-8555-555555555555");

    private static JsonElement Result(string overall, IEnumerable<object> findings, string[]? conditions = null) =>
        JsonSerializer.SerializeToElement(new { assessmentId = Assessment, overallStatus = overall, requiredConditions = conditions ?? [],
            consolidatedFindings = findings }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static object F(string code, string status, bool blocking = false, bool review = false, string details = "detail") =>
        new { dimension = "Regulatory", itemName = code, status, details, isBlocking = blocking, requiresHumanReview = review };

    private static ScreeningDecision Decide(JsonElement result, ScreeningRuleApplicability? a = null) =>
        ScreeningDecisionMapper.Decide(result, a ?? ScreeningRuleApplicability.AllApply);

    [Fact]
    public void All_24_rules_apply_by_default_and_the_label_says_it_is_pending()
    {
        Assert.Equal(24, ScreeningRuleApplicability.AllApply.Rules.Count);
        Assert.All(ScreeningRuleApplicability.NpdRuleCodes, c => Assert.True(ScreeningRuleApplicability.AllApply.Applies(c)));
        Assert.True(ScreeningRuleApplicability.AllApply.PendingConfirmation);
        Assert.Contains("Galappaththi", ScreeningRuleApplicability.AllApply.Label);
    }

    [Fact]
    public void Cleared_continues()
    {
        var d = Decide(Result("Cleared", [F("NPD-LOC-001", "Compliant"), F("NPD-LAND-001", "Compliant")]));
        Assert.Equal(ScreeningDecisionKinds.Cleared, d.Kind); Assert.Equal(Assessment, d.AssessmentId); Assert.Empty(d.MissingRuleInputs);
    }

    [Fact]
    public void Missing_input_on_an_applicable_rule_goes_back_to_the_officer_not_the_commissioner()
    {
        var d = Decide(Result("InsufficientInformation", [F("NPD-LOC-001", "Compliant"), F("NPD-FIN-001", "InsufficientInformation", details: "Investment amount is missing.")]));
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, d.Kind);
        Assert.Contains(d.MissingRuleInputs, m => m.StartsWith("NPD-FIN-001") && m.Contains("Investment amount"));
    }

    [Fact]
    public void A_non_compliant_rule_is_referred_to_the_commissioner_even_when_other_inputs_are_missing()
    {
        var d = Decide(Result("Blocked", [F("NPD-FIN-001", "InsufficientInformation"), F("NPD-ECO-001", "NonCompliant", blocking: true, details: "Protected area.")]));
        Assert.Equal(ScreeningDecisionKinds.CommissionerReview, d.Kind); Assert.Equal("C4_BLOCKED", d.ReasonCode); Assert.Contains("NPD-ECO-001", d.RuleCodes);
    }

    [Fact]
    public void A_rule_that_needs_review_waits_for_missing_input_first_like_C4_does()
    {
        var d = Decide(Result("InsufficientInformation", [F("NPD-RAT-001", "RequiresHumanReview", review: true), F("NPD-FIN-001", "InsufficientInformation")]));
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, d.Kind);
        Assert.Equal(ScreeningDecisionKinds.CommissionerReview, Decide(Result("RequiresReview", [F("NPD-RAT-001", "RequiresHumanReview", review: true)])).Kind);
    }

    [Fact]
    public void A_rule_that_needs_review_is_referred()
    {
        var d = Decide(Result("RequiresReview", [F("NPD-RAT-001", "RequiresHumanReview", review: true)]));
        Assert.Equal(ScreeningDecisionKinds.CommissionerReview, d.Kind); Assert.Equal("C4_REQUIRES_REVIEW", d.ReasonCode);
    }

    [Fact]
    public void Conditions_are_recorded_but_never_applied()
    {
        var d = Decide(Result("RecommendedWithConditions", [F("NPD-DRR-001", "Conditional", details: "Provide a drainage plan.")], ["Lessee must file a drainage plan."]));
        Assert.Equal(ScreeningDecisionKinds.CommissionerReview, d.Kind); Assert.Equal("C4_RECOMMENDED_WITH_CONDITIONS", d.ReasonCode);
        Assert.Contains("Lessee must file a drainage plan.", d.Conditions);
        Assert.Contains(d.Conditions, c => c.StartsWith("NPD-DRR-001"));
    }

    [Fact]
    public void A_rule_marked_not_applicable_is_ignored_and_the_case_can_clear()
    {
        var applicability = ScreeningRuleApplicability.FromJson("""{"rules":[{"code":"NPD-FIN-001","applies":false},{"code":"NPD-LOC-001","applies":true}]}""");
        var d = Decide(Result("InsufficientInformation", [F("NPD-LOC-001", "Compliant"), F("NPD-FIN-001", "InsufficientInformation")]), applicability);
        Assert.Equal(ScreeningDecisionKinds.Cleared, d.Kind);
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, Decide(Result("InsufficientInformation", [F("NPD-FIN-001", "InsufficientInformation")])).Kind);
    }

    [Fact]
    public void The_advisory_lease_rules_never_hold_a_case_for_missing_input()
    {
        var d = Decide(Result("Cleared", [F("NPD-LOC-001", "Compliant"), F("LEASE-ELIG-001", "InsufficientInformation"), F("LEASE-DOC-001", "InsufficientInformation")]));
        Assert.Equal(ScreeningDecisionKinds.Cleared, d.Kind);
    }

    [Fact]
    public void An_unknown_overall_status_is_never_treated_as_cleared() =>
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, Decide(Result("Surprise", [])).Kind);

    [Fact]
    public void Overall_status_alone_decides_when_no_finding_explains_it()
    {
        Assert.Equal(ScreeningDecisionKinds.CommissionerReview, Decide(Result("Blocked", [])).Kind);
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, Decide(Result("InsufficientInformation", [])).Kind);
    }

    [Fact]
    public void An_unreadable_applicability_file_means_every_rule_applies()
    {
        Assert.Equal(24, ScreeningRuleApplicability.FromJson("not json").Rules.Count);
        Assert.Equal(24, ScreeningRuleApplicability.FromJson(null).Rules.Count);
    }

    [Fact]
    public void The_same_assessment_always_gives_the_same_correlation_id() =>
        Assert.Equal(ScreeningDecisionMapper.CorrelationFor(Assessment), ScreeningDecisionMapper.CorrelationFor(Assessment));

    // ---- applicability profiles ----
    private static string RepoFile(string name)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var f = Path.Combine(d.FullName, "docs", "configuration", "pending-approval", name);
            if (File.Exists(f)) return f;
            f = Path.Combine(d.FullName, "StateLandGovernance", "docs", "configuration", "pending-approval", name);
            if (File.Exists(f)) return f;
        }
        throw new FileNotFoundException(name);
    }

    [Fact]
    public void The_default_file_has_all_24_rules_applying_and_is_the_default_profile()
    {
        var a = ScreeningRuleApplicability.FromJson(File.ReadAllText(RepoFile("npd-rule-applicability.json")));
        Assert.Equal(24, a.Rules.Count); Assert.All(a.Rules.Values, v => Assert.True(v));
        Assert.True(a.IsDefaultProfile); Assert.Equal("default", a.Profile);
    }

    [Fact]
    public void The_demo_file_marks_only_the_19_rules_with_no_input_source_and_carries_the_required_title()
    {
        var a = ScreeningRuleApplicability.FromJson(File.ReadAllText(RepoFile("npd-rule-applicability.demo.json")));
        Assert.Equal("demo", a.Profile); Assert.False(a.IsDefaultProfile); Assert.True(a.PendingConfirmation);
        Assert.Equal("DEMO CONFIGURATION, APPLICABILITY NOT YET CONFIRMED BY MR. T. GALAPPATHTHI", a.Label);
        var notApplicable = a.Rules.Where(r => !r.Value).Select(r => r.Key).ToHashSet();
        Assert.Equal(19, notApplicable.Count);
        foreach (var applies in new[] { "NPD-LOC-001", "NPD-LAND-001", "NPD-CONS-001", "NPD-RAT-001", "NPD-EVD-001" }) Assert.True(a.Applies(applies));
        Assert.Equal(24, a.Rules.Count);
    }

    [Fact]
    public void With_the_demo_profile_a_case_whose_only_gaps_are_unsourced_rules_can_clear_and_with_the_default_it_cannot()
    {
        var unsourced = new[] { "NPD-BUD-001", "NPD-FIN-001", "NPD-RISK-001" };
        var findings = new[] { F("NPD-LOC-001", "Compliant"), F("NPD-LAND-001", "Compliant") }
            .Concat(unsourced.Select(c => F(c, "InsufficientInformation"))).ToArray();
        var demo = ScreeningRuleApplicability.FromJson(File.ReadAllText(RepoFile("npd-rule-applicability.demo.json")));
        Assert.Equal(ScreeningDecisionKinds.Cleared, Decide(Result("InsufficientInformation", findings), demo).Kind);
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, Decide(Result("InsufficientInformation", findings)).Kind);
    }

    [Fact]
    public void The_profile_name_is_read_from_the_file_and_defaults_to_default()
    {
        Assert.Equal("default", ScreeningRuleApplicability.FromJson("""{"rules":[{"code":"NPD-LOC-001","applies":true}]}""").Profile);
        Assert.Equal("demo", ScreeningRuleApplicability.FromJson("""{"profile":"demo","rules":[{"code":"NPD-LOC-001","applies":true}]}""").Profile);
        Assert.Equal("default", ScreeningRuleApplicability.AllApply.Profile);
    }

    [Fact]
    public void The_applicant_tracking_DTO_carries_one_status_line_and_no_screening_finding_or_reason()
    {
        var names = typeof(StateLandGovernance.WorkflowGovernance.Application.Queries.ApplicantCaseTrackingDto).GetProperties().Select(p => p.Name).ToArray();
        Assert.Contains("StatusLine", names);
        Assert.DoesNotContain(names, n => n.Contains("Finding", StringComparison.OrdinalIgnoreCase) || n.Contains("Screening", StringComparison.OrdinalIgnoreCase)
            || n.Contains("ReasonCode", StringComparison.OrdinalIgnoreCase) || n.Contains("Decision", StringComparison.OrdinalIgnoreCase) || n.Contains("Rule", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Condition", StringComparison.OrdinalIgnoreCase) || n.Contains("Referral", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Under review by the Land Commissioner", StateLandGovernance.WorkflowGovernance.Application.Queries.ApplicantStatusLines.UnderCommissionerReview);
    }
}
