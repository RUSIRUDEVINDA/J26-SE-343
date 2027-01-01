namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.Screening;
using Xunit;

/// <summary>Stage U: a "Clear" that C4 produced because C3 supplied no input is never counted as satisfied.
/// C4's result cannot say "input unavailable" (GovernanceScreeningContracts.cs:149-158; Orchestrate...Command.cs:417-447 returns Clear for null input),
/// so C3 reads the C4 input it stored. Development assumption, pending owner confirmation. Synthetic data only.</summary>
public sealed class NoSpatialEvidenceDecisionTests
{
    private static readonly Guid Assessment = Guid.Parse("a6666666-6666-4666-8666-666666666666");
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static JsonElement Result(string overall, params object[] findings) =>
        JsonSerializer.SerializeToElement(new { assessmentId = Assessment, overallStatus = overall, requiredConditions = Array.Empty<string>(), consolidatedFindings = findings }, Web);
    private static object F(string code, string status = "Compliant", string dimension = "Regulatory") =>
        new { dimension, itemName = code, status, details = "C4 says " + status, isBlocking = false, requiresHumanReview = false };

    private static readonly object[] AllClear =
    [
        F("NPD-LOC-001"), F("NPD-LAND-001"),
        F("Parcel Overlap Check", "Clear", "Conflict"), F("Existing Lease Conflict", "Clear", "Conflict"), F("Concurrent Applications", "Clear", "Conflict"),
    ];

    private static string Input(bool spatial, bool adjacent = true, bool concurrent = true)
    {
        var o = new Dictionary<string, object?> { ["caseId"] = "synthetic", ["concurrentApplications"] = concurrent ? Array.Empty<object>() : null };
        o["spatialEvidence"] = spatial ? new Dictionary<string, object?> { ["hasOverlappingParcels"] = false, ["adjacentLeases"] = adjacent ? Array.Empty<object>() : null } : null;
        return JsonSerializer.Serialize(o, Web);
    }

    private static ScreeningDecision Decide(JsonElement r, string? input) =>
        ScreeningDecisionMapper.Decide(r, ScreeningRuleApplicability.AllApply, ScreeningInputCoverage.FromInput(input));

    [Fact]
    public void A_not_covered_case_with_every_other_rule_satisfied_goes_to_the_commissioner_and_is_never_cleared()
    {
        var d = Decide(Result("Cleared", AllClear), Input(spatial: false));
        Assert.Equal(ScreeningDecisionKinds.CommissionerReview, d.Kind);
        Assert.Equal("NO_SPATIAL_EVIDENCE", d.ReasonCode);
        Assert.NotEqual(ScreeningDecisionKinds.Cleared, d.Kind);
        Assert.Contains("Not assessed: no C1 spatial evidence", d.Reason);
        Assert.NotNull(d.NotAssessed);
        Assert.Contains(d.NotAssessed!, n => n.StartsWith("Parcel Overlap Check") && n.Contains("no C1 spatial evidence"));
        Assert.Contains(d.NotAssessed!, n => n.StartsWith("Existing Lease Conflict") && n.Contains("no C1 spatial evidence"));
        Assert.DoesNotContain(d.NotAssessed!, n => n.StartsWith("Concurrent Applications"));
    }

    [Fact]
    public void A_confirmed_parcel_with_real_C1_data_still_clears_as_before()
    {
        var d = Decide(Result("Cleared", AllClear), Input(spatial: true));
        Assert.Equal(ScreeningDecisionKinds.Cleared, d.Kind);
        Assert.Empty(d.NotAssessed ?? []);
    }

    [Fact]
    public void Older_records_without_a_stored_input_decide_exactly_as_before()
    {
        Assert.Equal(ScreeningDecisionKinds.Cleared, Decide(Result("Cleared", AllClear), null).Kind);
        Assert.Equal(ScreeningDecisionKinds.Cleared, Decide(Result("Cleared", AllClear), "not json").Kind);
    }

    [Fact]
    public void A_Clear_whose_input_is_unavailable_on_a_confirmed_parcel_is_not_counted_and_the_case_goes_back()
    {
        var d = Decide(Result("Cleared", AllClear), Input(spatial: true, adjacent: false));
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, d.Kind);
        Assert.Equal("C4_INPUT_UNAVAILABLE", d.ReasonCode);
        Assert.Contains(d.NotAssessed!, n => n.StartsWith("Existing Lease Conflict") && n.Contains("input unavailable"));
        Assert.DoesNotContain(d.NotAssessed!, n => n.StartsWith("Parcel Overlap Check"));
    }

    [Fact]
    public void A_missing_concurrent_application_list_is_not_counted_as_clear()
    {
        var d = Decide(Result("Cleared", AllClear), Input(spatial: true, concurrent: false));
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, d.Kind);
        Assert.Contains(d.NotAssessed!, n => n.StartsWith("Concurrent Applications"));
    }

    [Fact]
    public void A_real_non_compliant_rule_still_wins_over_the_not_assessed_note()
    {
        var d = Decide(Result("Blocked", F("NPD-LOC-001", "NonCompliant"), F("Parcel Overlap Check", "Clear", "Conflict")), Input(spatial: false));
        Assert.Equal(ScreeningDecisionKinds.CommissionerReview, d.Kind);
        Assert.Equal("C4_BLOCKED", d.ReasonCode);
    }

    [Fact]
    public void Missing_rule_input_still_goes_back_to_the_officer_even_without_spatial_evidence()
    {
        var d = Decide(Result("InsufficientInformation", F("NPD-FIN-001", "InsufficientInformation"), F("Parcel Overlap Check", "Clear", "Conflict")), Input(spatial: false));
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, d.Kind);
    }

    [Fact]
    public void The_decision_carries_no_applicant_facing_type()
    {
        // The applicant tracking DTO has no screening member at all: only a one-line StatusLine (GetApplicantCaseTrackingQuery.cs:12-23).
        var members = typeof(StateLandGovernance.WorkflowGovernance.Application.Queries.ApplicantCaseTrackingDto).GetProperties().Select(p => p.PropertyType).ToList();
        Assert.DoesNotContain(members, t => t == typeof(ScreeningDecision) || t == typeof(ScreeningInputCoverage));
        Assert.DoesNotContain(typeof(StateLandGovernance.WorkflowGovernance.Application.Queries.ApplicantCaseTrackingDto).GetProperties(),
            p => p.Name.Contains("NotAssessed", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Spatial", StringComparison.OrdinalIgnoreCase));
    }
}
