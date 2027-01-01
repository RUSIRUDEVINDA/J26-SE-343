using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.Mappings;

namespace StateLandGovernance.UnitTests.WorkflowGovernance.Tools;

public sealed class MatchingParcelFixtureTests
{
    private static JsonElement Parcel(string json) => JsonDocument.Parse(json).RootElement.Clone();
    private const string ColomboHa = """{"id":"78863ea4-3dda-cc8a-5c58-23a5bc35cf7e","identifier":{"cadastralNumber":"CMB-TEST-1"},"location":{"province":"Western","district":"Colombo","divisionalSecretariat":"Thimbirigasyaya"},"area":{"value":12.5877,"unit":2}}""";

    [Fact]
    public void Facts_carry_the_parcels_district_and_ds_and_every_routing_fact_is_present()
    {
        var facts = MatchingParcelFixture.Facts(Parcel(ColomboHa));
        Assert.Equal("Colombo", facts["district"]);
        Assert.Equal("Thimbirigasyaya", facts["divisional_secretariat_division"]);
        foreach (var key in new[] { "applicant_name", "project_title", "project_purpose", "land_location", "land_extent", "land_extent_unit",
                     "requested_lease_period", "proposed_land_use", "investment_amount", "investment_currency" })
            Assert.False(string.IsNullOrWhiteSpace(facts[key]), key);
        Assert.Contains("Colombo", facts["land_location"]);
        Assert.All(new[] { "applicant_name", "project_title", "project_purpose" }, k => Assert.Contains(MatchingParcelFixture.Label, facts[k]));
    }

    [Theory]
    [InlineData("""{"value":12.5877,"unit":2}""", "hectares")]
    [InlineData("""{"value":31.1,"unit":3}""", "acres")]
    [InlineData("""{"value":50000,"unit":1}""", "square metres")]
    [InlineData("""{"value":12.5,"unit":"ha"}""", "hectares")]
    public void Extent_uses_the_parcels_own_value_and_unit_so_the_difference_is_within_tolerance(string area, string unit)
    {
        var facts = MatchingParcelFixture.Facts(Parcel($$"""{"identifier":{"cadastralNumber":"X"},"location":{"district":"Colombo","divisionalSecretariat":"D"},"area":{{area}}}"""));
        Assert.Equal(unit, facts["land_extent_unit"]);
        var verified = LandExtentNormalizer.TryNormalizeToHectares(facts["land_extent"], facts["land_extent_unit"]);
        var raw = JsonDocument.Parse(area).RootElement;
        var parcelHa = LandExtentNormalizer.TryNormalizeToHectares(raw.GetProperty("value").GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture), unit);
        Assert.NotNull(verified); Assert.NotNull(parcelHa);
        Assert.True(Math.Abs(verified!.Value - parcelHa!.Value) / parcelHa.Value <= 0.20m);
    }

    [Theory]
    [InlineData("""{"identifier":{"cadastralNumber":"X"},"location":{"district":"","divisionalSecretariat":"D"},"area":{"value":1,"unit":2}}""")]
    [InlineData("""{"identifier":{"cadastralNumber":"X"},"location":{"district":"C"},"area":{"value":1,"unit":2}}""")]
    [InlineData("""{"identifier":{"cadastralNumber":"X"},"location":{"district":"C","divisionalSecretariat":"D"},"area":{"value":0,"unit":2}}""")]
    [InlineData("""{"identifier":{"cadastralNumber":"X"},"location":{"district":"C","divisionalSecretariat":"D"},"area":{"value":1,"unit":9}}""")]
    public void An_incomplete_parcel_is_refused_instead_of_guessing(string body) =>
        Assert.Throws<InvalidOperationException>(() => MatchingParcelFixture.Facts(Parcel(body)));

    [Theory]
    [InlineData("127.0.0.1", "c3_wf_run_20261223", "true", true)]
    [InlineData("localhost", "C3_wf_demo", "TRUE", true)]
    [InlineData("127.0.0.1", "state_land_governance", "true", false)]
    [InlineData("127.0.0.1", "state_land_governance_c4", "true", false)]
    [InlineData("127.0.0.1", "portal_accounts_local", "true", false)]
    [InlineData("127.0.0.1", "c3_wf_run_20261223", null, false)]
    [InlineData("127.0.0.1", "c3_wf_run_20261223", "false", false)]
    [InlineData("db.example.org", "c3_wf_run_20261223", "true", false)]
    [InlineData("127.0.0.1", null, "true", false)]
    public void Only_a_local_c3_copy_with_the_explicit_flag_is_accepted(string? host, string? db, string? flag, bool allowed) =>
        Assert.Equal(allowed, MatchingParcelFixture.TargetAllowed(host, db, flag));

    [Fact]
    public void The_fixture_has_its_own_ids_and_leaves_case_041_alone()
    {
        Assert.Equal("de4c0000-0000-4000-8000-000000000042", MatchingParcelFixture.CaseId);
        Assert.NotEqual("de4c0000-0000-4000-8000-000000000041", MatchingParcelFixture.CaseId);
        Assert.NotEqual("de4c0000-0000-4000-8000-000000000044", MatchingParcelFixture.DocumentId);
    }

    [Fact]
    public void The_not_covered_fixture_is_a_labelled_synthetic_case_with_its_own_ids_and_no_parcel()
    {
        var facts = MatchingParcelFixture.NotCoveredFacts();
        Assert.NotEqual(MatchingParcelFixture.CaseId, MatchingParcelFixture.NotCoveredCaseId);
        Assert.NotEqual(MatchingParcelFixture.DocumentId, MatchingParcelFixture.NotCoveredDocumentId);
        Assert.Contains("NOT-COVERED-BY-C1", MatchingParcelFixture.NotCoveredReference);
        Assert.Contains("synthetic", facts["applicant_name"]);
        foreach (var code in new[] { "applicant_name", "proposed_land_use", "land_extent", "land_extent_unit", "requested_lease_period", "investment_amount", "investment_currency", "district", "divisional_secretariat_division" })
            Assert.False(string.IsNullOrWhiteSpace(facts[code]), code);
        Assert.DoesNotContain(facts.Keys, k => k.Contains("parcel", StringComparison.OrdinalIgnoreCase));
    }
}
