using System.Globalization;
using System.Text.Json;

/// <summary>Pure rules for the synthetic fixture case that matches one real C1 parcel. No I/O, so it can be unit-tested.
/// Development assumption, pending owner confirmation: the fixture only exists to exercise the workflow on a copy database.</summary>
internal static class MatchingParcelFixture
{
    public const string CaseId = "de4c0000-0000-4000-8000-000000000042";
    public const string DocumentId = "de4c0000-0000-4000-8000-000000000046";
    public const string Reference = "DEVELOPMENT-FIXTURE-SYNTHETIC-042";
    public const string Label = "development fixture, synthetic, not a real application";

    /// <summary>Second synthetic case, for the "C1 has no parcel for this proposal" state. It has no parcel and reads nothing from C1.</summary>
    public const string NotCoveredCaseId = "de4c0000-0000-4000-8000-000000000043";
    public const string NotCoveredDocumentId = "de4c0000-0000-4000-8000-000000000047";
    public const string NotCoveredReference = "DEVELOPMENT-FIXTURE-SYNTHETIC-043-NOT-COVERED-BY-C1";

    /// <summary>Fixed synthetic facts for a case with no C1 parcel. District and division are the same names the 042 fixture takes from its C1 parcel.</summary>
    public static IReadOnlyDictionary<string, string> NotCoveredFacts() => new Dictionary<string, string>
    {
        ["applicant_name"] = "DEVELOPMENT SYNTHETIC APPLICANT (" + Label + ")",
        ["project_title"] = "Development fixture project, no C1 parcel (" + Label + ")",
        ["project_purpose"] = "Synthetic agricultural purpose used to exercise the workflow (" + Label + ")",
        ["land_location"] = "Colombo, Colombo (no C1 parcel)",
        ["district"] = "Colombo",
        ["divisional_secretariat_division"] = "Colombo",
        ["land_extent"] = "5",
        ["land_extent_unit"] = "acres",
        ["requested_lease_period"] = "30 years",
        ["proposed_land_use"] = "Agriculture",
        ["investment_amount"] = "1000000",
        ["investment_currency"] = "LKR",
    };

    /// <summary>The fixture may only be written to a local c3_* copy that the operator explicitly enabled. Never the main database.</summary>
    public static bool TargetAllowed(string? host, string? database, string? allowIsolatedFlag) =>
        host is "localhost" or "127.0.0.1"
        && database?.StartsWith("c3_", StringComparison.OrdinalIgnoreCase) == true
        && string.Equals(allowIsolatedFlag, "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Verified facts for the case, from one C1 parcel body (non-personal columns only). Extent and unit are the parcel's own.</summary>
    public static IReadOnlyDictionary<string, string> Facts(JsonElement parcel)
    {
        var location = parcel.GetProperty("location");
        var district = Required(location, "district");
        var ds = Required(location, "divisionalSecretariat");
        var area = parcel.GetProperty("area");
        var unit = area.GetProperty("unit");
        var unitText = unit.ValueKind == JsonValueKind.Number
            ? unit.GetInt32() switch { 1 => "square metres", 2 => "hectares", 3 => "acres", _ => throw new InvalidOperationException("Unsupported C1 area unit.") }
            : unit.GetString() switch { "ha" or "hectares" => "hectares", "acres" => "acres", "m2" => "square metres", var other => other ?? throw new InvalidOperationException("C1 area unit missing.") };
        var value = area.GetProperty("value").GetDecimal();
        if (value <= 0) throw new InvalidOperationException("C1 parcel extent must be positive.");
        var cadastral = parcel.GetProperty("identifier").GetProperty("cadastralNumber").GetString() ?? "unknown";
        return new Dictionary<string, string>
        {
            ["applicant_name"] = "DEVELOPMENT SYNTHETIC APPLICANT (" + Label + ")",
            ["project_title"] = "Development fixture project (" + Label + ")",
            ["project_purpose"] = "Synthetic agricultural purpose used to exercise the workflow (" + Label + ")",
            ["land_location"] = $"{ds}, {district} (C1 parcel {cadastral})",
            ["district"] = district,
            ["divisional_secretariat_division"] = ds,
            ["land_extent"] = value.ToString("0.####", CultureInfo.InvariantCulture),
            ["land_extent_unit"] = unitText,
            ["requested_lease_period"] = "30 years",
            ["proposed_land_use"] = "Agriculture",
            ["investment_amount"] = "1000000",
            ["investment_currency"] = "LKR",
        };
    }

    private static string Required(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim() : throw new InvalidOperationException($"C1 parcel has no {name}.");
}
