namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Text.Json;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using Xunit;

/// <summary>
/// Stage 1: the optional C4 inputs are passed from VERIFIED facts only (null otherwise), and the case's active execution id
/// is carried but never changes whether a stored screening is current. Synthetic values; no database.
/// </summary>
public sealed class NpdInputWiringTests
{
    private static readonly Guid ParcelId = Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc");
    private static readonly Guid Officer = Guid.Parse("dddddddd-dddd-4ddd-8ddd-dddddddddddd");

    public static Dictionary<string, string> BaseFacts() => new()
    {
        ["applicant_name"] = "TEST ONLY", ["proposed_land_use"] = "Agriculture", ["land_extent"] = "10", ["land_extent_unit"] = "acres",
        ["requested_lease_period"] = "30 years", ["investment_amount"] = "250000", ["investment_currency"] = "LKR",
        ["district"] = "Colombo", ["divisional_secretariat_division"] = "Colombo",
    };

    public static CaseScreeningSource MakeSource(Dictionary<string, string> facts, bool confirmed, Guid? activeExecution = null, Guid? caseId = null)
    {
        var id = caseId ?? Guid.NewGuid();
        var entries = facts.Select(f => new { sourceExtractedFactId = Guid.NewGuid(), factCode = f.Key, effectiveValue = new { canonicalValue = f.Value } }).ToArray();
        var snapshot = JsonSerializer.Deserialize<VerifiedFactSnapshotDto>(JsonSerializer.Serialize(new
        {
            id = Guid.NewGuid(), governedDocumentId = Guid.NewGuid(), documentVersionId = Guid.NewGuid(), publishedAt = DateTime.UtcNow, entries
        }), CaseScreeningService.JsonOptions)!;
        var pages = entries.Select(e => JsonSerializer.Deserialize<CandidateFactDto>(JsonSerializer.Serialize(new
            { id = e.sourceExtractedFactId, factCode = e.factCode, pageNumber = 3 }), CaseScreeningService.JsonOptions)!).ToList();
        return new CaseScreeningSource(id, "APP-WIRING-1", snapshot, [], ParcelId, "", pages,
            confirmed ? new ConfirmedParcelLink(Guid.NewGuid(), ParcelId, Officer, DateTime.UtcNow) : null, activeExecution);
    }

    public static JsonElement MakeParcel(string district = "Colombo", decimal areaValue = 100m, object? unit = null) =>
        JsonSerializer.SerializeToElement(new
        {
            id = ParcelId, identifier = new { cadastralNumber = "TEST-C1" }, area = new { value = areaValue, unit = unit ?? 2 },
            location = new { province = "Western", district, divisionalSecretariat = "Colombo" },
            spatial = new { coordinateSystem = "EPSG:4326", centroidLatitude = 7d, centroidLongitude = 80d }
        });

    public static ScreeningEvidenceContext MakeEvidence(CaseScreeningSource source)
    {
        var governance = new GovernanceEvidence("TEST-ONLY-SOURCE", false, false, false, false, false,
            Array.Empty<ScreeningComplaintEvidenceDto>(), Array.Empty<ConcurrentApplicationEvidenceDto>());
        var spatial = new SpatialReviewEvidence("TEST-ONLY-SURVEY", false, Array.Empty<C1AdjacentLeaseEvidenceDto>(), Array.Empty<C1SpatialConstraintItemDto>());
        return new ScreeningEvidenceContext("TEST-v1", JsonSerializer.Serialize(governance, CaseScreeningService.JsonOptions),
            JsonSerializer.Serialize(spatial, CaseScreeningService.JsonOptions), Array.Empty<string>(), source.CaseId, source.ParcelId);
    }

    private static GovernanceScreeningCaseInputDto Build(CaseScreeningSource source) =>
        JsonSerializer.Deserialize<GovernanceScreeningCaseInputDto>(
            ConsolidatedCaseScreeningAdapter.BuildInput(source, MakeParcel(), MakeEvidence(source), "digest"), CaseScreeningService.JsonOptions)!;

    [Fact]
    public void Verified_facts_are_passed_to_the_new_optional_inputs()
    {
        var facts = BaseFacts();
        facts["land_location"] = "Test village, Test road";
        facts["project_purpose"] = "Coconut cultivation (test)";
        var input = Build(MakeSource(facts, confirmed: true));
        Assert.Equal("Agriculture", input.LandType);
        Assert.Equal("Test village, Test road", input.LocationDescription);
        Assert.Equal("Coconut cultivation (test)", input.PolicyAlignmentExplanation);
        Assert.Contains("TEST-C1", input.AllocationDetails);
        Assert.Contains("100", input.AllocationDetails);
    }

    [Fact]
    public void Facts_that_are_not_verified_are_not_passed()
    {
        var input = Build(MakeSource(BaseFacts(), confirmed: true));
        Assert.Null(input.LocationDescription);
        Assert.Null(input.PolicyAlignmentExplanation);
    }

    [Fact]
    public void Blank_values_are_treated_as_not_verified()
    {
        var facts = BaseFacts(); facts["land_location"] = "   "; facts["project_purpose"] = "";
        var input = Build(MakeSource(facts, confirmed: true));
        Assert.Null(input.LocationDescription);
        Assert.Null(input.PolicyAlignmentExplanation);
    }

    [Fact]
    public void Project_description_is_the_fallback_for_the_policy_explanation()
    {
        var facts = BaseFacts(); facts["project_description"] = "A description (test)";
        Assert.Equal("A description (test)", Build(MakeSource(facts, confirmed: true)).PolicyAlignmentExplanation);
    }

    [Fact]
    public void Allocation_details_come_only_from_a_confirmed_parcel()
    {
        Assert.Null(Build(MakeSource(BaseFacts(), confirmed: false)).AllocationDetails);
        Assert.NotNull(Build(MakeSource(BaseFacts(), confirmed: true)).AllocationDetails);
    }

    [Fact]
    public void No_execution_gives_a_null_workflow_run_id()
    {
        Assert.Null(Build(MakeSource(BaseFacts(), confirmed: true)).WorkflowRunId);
    }

    [Fact]
    public void An_active_execution_is_passed_as_the_workflow_run_id()
    {
        var run = Guid.NewGuid();
        Assert.Equal(run, Build(MakeSource(BaseFacts(), confirmed: true, activeExecution: run)).WorkflowRunId);
    }

    [Fact]
    public void Starting_an_execution_does_not_make_a_stored_input_stale()
    {
        var caseId = Guid.NewGuid();
        var before = ConsolidatedCaseScreeningAdapter.BuildInput(MakeSource(BaseFacts(), true, null, caseId), MakeParcel(), MakeEvidence(MakeSource(BaseFacts(), true, null, caseId)), "d");
        var run = Guid.NewGuid();
        var after = ConsolidatedCaseScreeningAdapter.BuildInput(MakeSource(BaseFacts(), true, run, caseId), MakeParcel(), MakeEvidence(MakeSource(BaseFacts(), true, run, caseId)), "d");
        Assert.NotEqual(before, after);   // the run id is in the request
        Assert.Contains("workflowRunId", after);
        // ... but the currency comparison ignores it. (The two snapshots differ only in ids generated per call, so compare the helper on one input.)
        Assert.Equal(CaseScreeningService.WithoutRunId(after), CaseScreeningService.WithoutRunId(after.Replace(run.ToString("D"), Guid.NewGuid().ToString("D"))));
        Assert.DoesNotContain("workflowRunId", CaseScreeningService.WithoutRunId(after)!);
    }

    [Fact]
    public void The_run_id_helper_leaves_other_input_alone()
    {
        Assert.Null(CaseScreeningService.WithoutRunId(null));
        Assert.Equal("{\"a\":1}", CaseScreeningService.WithoutRunId("{\"a\":1,\"workflowRunId\":\"x\"}"));
        Assert.Equal("not json", CaseScreeningService.WithoutRunId("not json"));
    }
}
