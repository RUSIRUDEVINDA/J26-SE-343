namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

/// <summary>
/// C3-owned mapping from the institution names that accounts and claims carry to the institution codes that
/// generated plan stages use. Demo and legacy accounts use short names (for example COMMISSIONER), while the
/// stage chain uses LCGD, SURVEY_DEPARTMENT and so on, and an exact string comparison never matches.
/// This only normalises names for stage matching and the inbox. It never grants anything, and it does not
/// change how any claim is issued.
/// </summary>
public static class InstitutionAliases
{
    /// <summary>Alias (upper case) to the canonical stage institution code.</summary>
    public static readonly IReadOnlyDictionary<string, string> Map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        // Base chain: names used by demo accounts and the fulfillment catalogue.
        ["COMMISSIONER"] = "LCGD",
        ["LAND_COMMISSIONER"] = "LCGD",
        ["SURVEY"] = "SURVEY_DEPARTMENT",
        ["VALUATION"] = "VALUATION_DEPARTMENT",
        ["MINISTRY"] = "MINISTRY_OF_LANDS",
        ["MINISTRY_LANDS"] = "MINISTRY_OF_LANDS",
        ["MINISTER"] = "MINISTER_OF_LANDS",
        ["PROVINCIAL"] = "PROVINCIAL_LC",
        ["INTERPROVINCIAL"] = "INTER_PROVINCIAL_LC",
        ["INTER_PROVINCIAL"] = "INTER_PROVINCIAL_LC",
        // Codes added by routing-rules.json.
        ["CABINET"] = "CABINET_OF_MINISTERS",
        ["AGRARIAN"] = "AGRARIAN_DEVELOPMENT_DEPARTMENT",
        ["PLANTATION"] = "STATE_PLANTATION_BODIES",
        ["FISHERIES"] = "FISHERIES_DEPARTMENT",
        ["BOI"] = "BOARD_OF_INVESTMENT",
        ["NHDA"] = "NATIONAL_HOUSING_DEVELOPMENT_AUTHORITY",
        ["GSMB"] = "GEOLOGICAL_SURVEY_AND_MINES_BUREAU",
        ["SEA"] = "SUSTAINABLE_ENERGY_AUTHORITY",
        ["CEB"] = "CEYLON_ELECTRICITY_BOARD",
        ["PORTS"] = "SRI_LANKA_PORTS_AUTHORITY",
        ["MAHAWELI"] = "MAHAWELI_AUTHORITY",
        ["RDA"] = "ROAD_DEVELOPMENT_AUTHORITY",
        ["RAILWAYS"] = "SRI_LANKA_RAILWAYS",
        ["NBRO"] = "NATIONAL_BUILDING_RESEARCH_ORGANISATION",
        // Codes that already existed before the rule set.
        ["AGRICULTURE"] = "DEPARTMENT_OF_AGRICULTURE",
        ["IRRIGATION"] = "IRRIGATION_DEPARTMENT",
        ["CEA"] = "CENTRAL_ENVIRONMENTAL_AUTHORITY",
        ["COAST_CONSERVATION"] = "COAST_CONSERVATION_DEPARTMENT",
        ["TOURISM"] = "TOURISM_DEVELOPMENT_AUTHORITY",
        ["SLTDA"] = "TOURISM_DEVELOPMENT_AUTHORITY",
        ["UDA"] = "URBAN_DEVELOPMENT_AUTHORITY",
        ["FOREST"] = "FOREST_DEPARTMENT",
        ["WILDLIFE"] = "WILDLIFE_CONSERVATION_DEPARTMENT",
        ["ARCHAEOLOGY"] = "DEPARTMENT_OF_ARCHAEOLOGY",
        ["NAQDA"] = "NATIONAL_AQUACULTURE_DEVELOPMENT_AUTHORITY",
    };

    /// <summary>Codes the fulfillment catalogue uses for a stage institution (the reverse direction).</summary>
    private static readonly IReadOnlyDictionary<string, string> CatalogueCodes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["DS"] = "DS",
        ["LCGD"] = "COMMISSIONER",
        ["SURVEY_DEPARTMENT"] = "SURVEY",
        ["VALUATION_DEPARTMENT"] = "VALUATION",
        ["MINISTRY_OF_LANDS"] = "MINISTRY_LANDS",
    };

    /// <summary>The canonical stage institution code for a claim value, or the trimmed upper-case value when it has no alias.</summary>
    public static string Canonical(string? institution)
    {
        if (string.IsNullOrWhiteSpace(institution)) return string.Empty;
        var trimmed = institution.Trim();
        return Map.TryGetValue(trimmed, out var canonical) ? canonical : trimmed.ToUpperInvariant();
    }

    /// <summary>True when a claim's institution and a stage's institution name the same office.</summary>
    public static bool Same(string? claimInstitution, string? stageInstitution) =>
        Canonical(claimInstitution).Length > 0 && Canonical(claimInstitution) == Canonical(stageInstitution);

    /// <summary>The institution code the fulfillment catalogue uses for this institution; the canonical code when the catalogue has no separate name.</summary>
    public static string CatalogueCode(string? institution)
    {
        var canonical = Canonical(institution);
        return CatalogueCodes.TryGetValue(canonical, out var code) ? code : canonical;
    }
}
