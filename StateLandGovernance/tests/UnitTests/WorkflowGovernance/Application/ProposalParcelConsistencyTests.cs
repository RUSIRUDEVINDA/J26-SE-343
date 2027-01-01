namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using Xunit;

/// <summary>
/// Stage 2: proposal versus the officer-confirmed parcel. Development assumption, pending owner confirmation: a district
/// mismatch blocks; an extent difference over 20 percent of the parcel needs an officer's acknowledgement.
/// </summary>
public sealed class ProposalParcelConsistencyTests
{
    private static readonly Guid Snapshot = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Parcel = Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc");
    private static readonly Guid Officer = Guid.Parse("dddddddd-dddd-4ddd-8ddd-dddddddddddd");

    private static Dictionary<string, string> Facts(string district = "Colombo", string extent = "10", string? unit = "acres") =>
        new() { ["district"] = district, ["land_extent"] = extent, ["land_extent_unit"] = unit ?? "" };

    private static ConsistencyResult Run(Dictionary<string, string> facts, JsonElement parcel, IReadOnlyList<ExtentAcknowledgementDto>? acks = null, Guid? snapshot = null) =>
        ProposalParcelConsistency.Evaluate(facts, parcel, snapshot ?? Snapshot, Parcel, acks);

    // 10 acres = 4.0469 ha
    private static JsonElement ParcelOf(string district = "Colombo", decimal value = 4.2m, object? unit = null) => NpdInputWiringTests.MakeParcel(district, value, unit);

    [Fact]
    public void A_matching_district_and_a_similar_extent_pass()
    {
        var result = Run(Facts(), ParcelOf(unit: 2));
        Assert.Empty(result.Blocking);
        Assert.False(result.ExtentAcknowledgementRequired);
    }

    [Fact]
    public void A_district_mismatch_blocks_with_the_documented_reason()
    {
        var result = Run(Facts(district: "Kandy"), ParcelOf(unit: 2));
        var reason = Assert.Single(result.Blocking);
        Assert.StartsWith("Proposal does not match the confirmed parcel (district)", reason);
        Assert.Contains("Kandy", reason); Assert.Contains("Colombo", reason);
    }

    [Theory]
    [InlineData("colombo ")]
    [InlineData("COLOMBO")]
    [InlineData("Colombo District")]
    public void District_comparison_ignores_case_spacing_and_a_trailing_word_district(string proposal) =>
        Assert.Empty(Run(Facts(district: proposal), ParcelOf(unit: 2)).Blocking);

    [Fact]
    public void An_extent_more_than_20_percent_away_needs_an_acknowledgement()
    {
        // 10 acres is 4.0469 ha against a 100 ha parcel.
        var result = Run(Facts(), ParcelOf(value: 100m, unit: 2));
        Assert.True(result.ExtentAcknowledgementRequired);
        Assert.NotNull(result.ExtentDigest);
        Assert.Contains(result.Blocking, b => b.Contains("acknowledge") && b.Contains("percent"));
    }

    [Fact]
    public void An_extent_within_20_percent_needs_nothing()
    {
        // 4.0469 ha against 4.6 ha is a 12 percent difference.
        var result = Run(Facts(), ParcelOf(value: 4.6m, unit: 2));
        Assert.Empty(result.Blocking); Assert.False(result.ExtentAcknowledgementRequired);
    }

    [Theory]
    [InlineData(null, "ha")]       // the verified unit is blank
    [InlineData("furlongs", "ha")] // the verified unit cannot be converted
    public void An_unknown_verified_unit_is_not_compared_and_says_so(string? unit, string _)
    {
        var result = Run(Facts(unit: unit), ParcelOf(value: 100m, unit: 2));
        Assert.Empty(result.Blocking); Assert.False(result.ExtentAcknowledgementRequired);
        Assert.Contains(result.Notes, n => n.StartsWith("Extent was not compared"));
    }

    [Fact]
    public void An_unknown_parcel_unit_is_not_compared_and_says_so()
    {
        var result = Run(Facts(), ParcelOf(value: 100m, unit: 99));
        Assert.Empty(result.Blocking);
        Assert.Contains(result.Notes, n => n.Contains("parcel's extent or unit is unknown"));
    }

    [Fact]
    public void An_acknowledgement_for_the_same_facts_and_parcel_clears_the_block()
    {
        var first = Run(Facts(), ParcelOf(value: 100m, unit: 2));
        var ack = new ExtentAcknowledgementDto(first.ExtentDigest!, Officer, DateTime.UtcNow, "Partial lease of a larger parcel (test)");
        var second = Run(Facts(), ParcelOf(value: 100m, unit: 2), [ack]);
        Assert.Empty(second.Blocking);
        Assert.Equal(ack, second.Acknowledgement);
        Assert.Contains(second.Notes, n => n.Contains("Acknowledged by officer") && n.Contains("Partial lease"));
    }

    [Fact]
    public void An_acknowledgement_goes_stale_when_the_verified_facts_change()
    {
        var first = Run(Facts(), ParcelOf(value: 100m, unit: 2));
        var ack = new ExtentAcknowledgementDto(first.ExtentDigest!, Officer, DateTime.UtcNow, "Partial lease of a larger parcel (test)");
        // A new snapshot (the facts were re-verified): same numbers, new snapshot id.
        Assert.NotEmpty(Run(Facts(), ParcelOf(value: 100m, unit: 2), [ack], Guid.NewGuid()).Blocking);
        // The verified extent changed.
        Assert.NotEmpty(Run(Facts(extent: "20"), ParcelOf(value: 100m, unit: 2), [ack]).Blocking);
    }

    [Fact]
    public void An_acknowledgement_goes_stale_when_the_parcel_changes()
    {
        var first = Run(Facts(), ParcelOf(value: 100m, unit: 2));
        var ack = new ExtentAcknowledgementDto(first.ExtentDigest!, Officer, DateTime.UtcNow, "Partial lease of a larger parcel (test)");
        Assert.NotEmpty(Run(Facts(), ParcelOf(value: 150m, unit: 2), [ack]).Blocking);
    }

    // ---- through the adapter: the reasons reach the officer's missing-input list ---------------------------------------
    private sealed class ParcelHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = path.EndsWith("/constraints") || path.EndsWith("/relationships") ? "{}" : json;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static async Task<PreparedCaseScreening> Prepare(CaseScreeningSource source, JsonElement parcel)
    {
        using var http = new HttpClient(new ParcelHandler(parcel.GetRawText()));
        var adapter = new ConsolidatedCaseScreeningAdapter(http, Options.Create(new CaseScreeningOptions()), new UnavailableScreeningEvidenceProvider());
        return await adapter.PrepareAsync(source, default);
    }

    [Fact]
    public async Task The_adapter_blocks_a_district_mismatch_for_a_confirmed_parcel()
    {
        var facts = NpdInputWiringTests.BaseFacts(); facts["district"] = "Kandy";
        var prepared = await Prepare(NpdInputWiringTests.MakeSource(facts, confirmed: true), NpdInputWiringTests.MakeParcel("Colombo", 4.2m, 2));
        Assert.Contains(prepared.MissingInputs, m => m.StartsWith("Proposal does not match the confirmed parcel (district)"));
    }

    [Fact]
    public async Task The_adapter_does_not_compare_when_there_is_no_confirmed_link()
    {
        var facts = NpdInputWiringTests.BaseFacts(); facts["district"] = "Kandy";
        var prepared = await Prepare(NpdInputWiringTests.MakeSource(facts, confirmed: false), NpdInputWiringTests.MakeParcel("Colombo", 4.2m, 2));
        Assert.DoesNotContain(prepared.MissingInputs, m => m.StartsWith("Proposal does not match"));
    }

    [Fact]
    public async Task The_adapter_reports_the_extent_digest_and_a_matching_acknowledgement_clears_it()
    {
        var facts = NpdInputWiringTests.BaseFacts();
        var parcel = NpdInputWiringTests.MakeParcel("Colombo", 100m, 2);
        var blocked = await Prepare(NpdInputWiringTests.MakeSource(facts, confirmed: true), parcel);
        Assert.True(blocked.ExtentAcknowledgementRequired);
        Assert.Contains(blocked.MissingInputs, m => m.Contains("An officer must acknowledge"));
        var source = NpdInputWiringTests.MakeSource(facts, confirmed: true);
        var run = ProposalParcelConsistency.Evaluate(source.Snapshot!.Entries.ToDictionary(e => e.FactCode, e => e.EffectiveValue.CanonicalValue, StringComparer.OrdinalIgnoreCase),
            parcel, source.Snapshot.Id, source.ParcelId!.Value, null);
        var cleared = await Prepare(source with { ExtentAcknowledgements = [new(run.ExtentDigest!, Officer, DateTime.UtcNow, "Partial lease of a larger parcel (test)")] }, parcel);
        Assert.DoesNotContain(cleared.MissingInputs, m => m.Contains("An officer must acknowledge"));
    }
}
