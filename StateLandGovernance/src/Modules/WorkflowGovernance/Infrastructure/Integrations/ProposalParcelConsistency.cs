namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations.Mappers;

/// <summary>What the proposal-versus-parcel comparison found. Blocking reasons stop screening; notes are shown to the officer.</summary>
public sealed record ConsistencyResult(IReadOnlyList<string> Blocking, IReadOnlyList<string> Notes,
    string? ExtentDigest, bool ExtentAcknowledgementRequired, ExtentAcknowledgementDto? Acknowledgement);

/// <summary>
/// Compares the VERIFIED proposal facts with the officer-confirmed C1 parcel. C3 only; C4 sees nothing different.
/// Development assumption, pending owner confirmation: a district mismatch blocks, and an extent difference of more than
/// 20 percent of the parcel's extent needs an officer's acknowledgement (who, when, reason). Both thresholds are named constants.
/// </summary>
public static class ProposalParcelConsistency
{
    public const decimal ExtentToleranceFraction = 0.20m;
    public const string ExtentAcknowledgementPurpose = StateLandGovernance.WorkflowGovernance.Application.Commands.CaseScreeningService.ExtentAcknowledgementPurpose;

    public static ConsistencyResult Evaluate(IReadOnlyDictionary<string, string> facts, JsonElement parcel, Guid snapshotId, Guid parcelId,
        IReadOnlyList<ExtentAcknowledgementDto>? acknowledgements)
    {
        var blocking = new List<string>(); var notes = new List<string>();

        var proposalDistrict = Get(facts, "district");
        var parcelDistrict = TryString(parcel, "location", "district");
        if (proposalDistrict is null || parcelDistrict is null)
            notes.Add("District was not compared: the verified district or the parcel's district is blank.");
        else if (!string.Equals(NormalizeDistrict(proposalDistrict), NormalizeDistrict(parcelDistrict), StringComparison.OrdinalIgnoreCase))
            blocking.Add($"Proposal does not match the confirmed parcel (district): the proposal says '{proposalDistrict}', the parcel is in '{parcelDistrict}'.");

        var proposalUnit = Get(facts, "land_extent_unit");
        var proposalHa = proposalUnit is null ? null : LandExtentNormalizer.TryNormalizeToHectares(Get(facts, "land_extent"), proposalUnit);
        var parcelHa = ParcelHectares(parcel);
        string? digest = null; var required = false; ExtentAcknowledgementDto? matched = null;
        if (proposalHa is null or <= 0)
            notes.Add("Extent was not compared: the verified extent or its unit is missing or not convertible to hectares.");
        else if (parcelHa is null or <= 0)
            notes.Add("Extent was not compared: the parcel's extent or unit is unknown or not convertible to hectares.");
        else
        {
            var difference = Math.Abs(proposalHa.Value - parcelHa.Value) / parcelHa.Value;
            if (difference > ExtentToleranceFraction)
            {
                required = true;
                digest = Digest(snapshotId, parcelId, proposalHa.Value, parcelHa.Value);
                var percent = Math.Round(difference * 100m, 1, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
                var text = $"Proposal extent {proposalHa.Value.ToString("0.####", CultureInfo.InvariantCulture)} ha differs from the confirmed parcel's {parcelHa.Value.ToString("0.####", CultureInfo.InvariantCulture)} ha by {percent} percent (more than {ExtentToleranceFraction * 100m:0} percent).";
                matched = acknowledgements?.LastOrDefault(a => a.Digest == digest);
                if (matched is null)
                {
                    blocking.Add(text + " An officer must acknowledge the difference, with a reason, before screening.");
                    if (acknowledgements is { Count: > 0 })
                        notes.Add("An earlier acknowledgement no longer applies because the verified facts or the parcel changed. Acknowledge again.");
                }
                else
                    notes.Add(text + $" Acknowledged by officer {matched.ActorId:D} on {matched.AtUtc:u}: {matched.Reason}");
            }
        }
        return new(blocking, notes, digest, required, matched);
    }

    /// <summary>Changes whenever the verified facts (new snapshot), the parcel, or either extent changes, which makes an older acknowledgement stale.</summary>
    public static string Digest(Guid snapshotId, Guid parcelId, decimal proposalHa, decimal parcelHa) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"{snapshotId:D}|{parcelId:D}|{proposalHa:F4}|{parcelHa:F4}")))).ToLowerInvariant();

    /// <summary>The published C1 AreaUnit contract: 1 m2, 2 ha, 3 acres. Anything else is unknown and is not compared.</summary>
    public static decimal? ParcelHectares(JsonElement parcel)
    {
        if (parcel.ValueKind != JsonValueKind.Object || !parcel.TryGetProperty("area", out var area) || area.ValueKind != JsonValueKind.Object
            || !area.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number)
            || !area.TryGetProperty("unit", out var unitElement)) return null;
        var unit = unitElement.ValueKind switch
        {
            JsonValueKind.Number when unitElement.TryGetInt32(out var code) => code switch { 1 => "m2", 2 => "ha", 3 => "acres", _ => null },
            JsonValueKind.String => unitElement.GetString(),
            _ => null
        };
        return string.IsNullOrWhiteSpace(unit) ? null : LandExtentNormalizer.TryNormalizeToHectares(number.ToString(CultureInfo.InvariantCulture), unit);
    }

    private static string? Get(IReadOnlyDictionary<string, string> facts, string code) =>
        facts.TryGetValue(code, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static string? TryString(JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element)) return null;
        }
        return element.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(element.GetString()) ? element.GetString()!.Trim() : null;
    }

    private static string NormalizeDistrict(string value)
    {
        var text = value.Trim();
        return text.EndsWith(" district", StringComparison.OrdinalIgnoreCase) ? text[..^9].Trim() : text;
    }
}
