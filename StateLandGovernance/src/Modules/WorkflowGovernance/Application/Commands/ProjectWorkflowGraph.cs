namespace StateLandGovernance.WorkflowGovernance.Application.Commands;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Globalization;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowPlanning;
using StateLandGovernance.WorkflowGovernance.Application.Mappings;

/// <summary>User-specified project topology; selection reasons and spatial coverage are supplied, never inferred.</summary>
public static class ProjectWorkflowGraph
{
    private static readonly string[] MandatorySequence =
        ["DS", "SURVEY_DEPARTMENT", "PROVINCIAL_LC", "INTER_PROVINCIAL_LC", "VALUATION_DEPARTMENT", "LCGD", "MINISTRY_OF_LANDS", "MINISTER_OF_LANDS"];
    private const string InterProvincialCode = "INTER_PROVINCIAL_LC";
    private const string MinisterCode = "MINISTER_OF_LANDS";
    private const string CabinetCode = "CABINET_OF_MINISTERS";

    /// <summary>The fixed approval chain and Cabinet. These are never added or suggested as external departments.</summary>
    public static bool IsReservedStage(string code) =>
        MandatorySequence.Contains(code, StringComparer.OrdinalIgnoreCase) || string.Equals(code, CabinetCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>Evidence strings that matching rules add to the plan (for example company registration documents).</summary>
    public static IReadOnlyList<string> RuleEvidence(RoutingPolicyDto policy, IReadOnlyDictionary<string, string> facts) =>
        policy.ProjectRouting?.RuleSet is { } ruleSet ? RoutingRuleEngine.Evaluate(ruleSet, facts).AddedEvidence : [];

    private static string CauseText(IEnumerable<RuleCause> causes) =>
        string.Join(" ", causes.Select(c => $"Added by rule {c.RuleId}: {c.Note}"));

    private static ProjectRoutingContext ApplyRules(ProjectRoutingContext configured, RuleEvaluation rules, IReadOnlyDictionary<string, string> facts)
    {
        // Institutions that are part of the fixed chain or the final decision are handled by the graph itself; every other
        // institution a rule adds becomes a parallel external review after DS, with the rule ids that caused it.
        var reasons = rules.Added
            .Where(entry => !MandatorySequence.Contains(entry.Key, StringComparer.OrdinalIgnoreCase)
                && !string.Equals(entry.Key, CabinetCode, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(entry => entry.Key, entry => CauseText(entry.Value), StringComparer.OrdinalIgnoreCase);
        facts.TryGetValue("district", out var district);
        var province = rules.Province ?? (string.IsNullOrWhiteSpace(district) ? null : district.Trim());
        return configured with { Provinces = province is null ? configured.Provinces : [province], SelectedDepartmentReasons = reasons };
    }

    public static string? SourceBindingError(ProjectRoutingContext context, StoredCaseScreening? assessment, bool isDevelopmentMock,
        bool allowDevelopmentDataset = false)
    {
        // Development assumption, pending owner confirmation: a labelled development routing dataset may serve a screening that has no
        // development spatial mock, only when explicitly enabled. The reverse (a mock screening with real routing) is never allowed.
        if (context.IsDevelopmentMock && !isDevelopmentMock && allowDevelopmentDataset) return null;
        if (context.IsDevelopmentMock != isDevelopmentMock)
            return "Routing spatial provenance differs from the screening evidence; development mocks cannot become real coverage.";
        try
        {
            using var source = JsonDocument.Parse(assessment?.SourceBindingsJson ?? "null");
            if (source.RootElement.ValueKind != JsonValueKind.Object) return "Routing requires the screening's exact spatial source/version binding.";
            if (isDevelopmentMock)
            {
                var spatial = source.RootElement.GetProperty("spatialProvenance");
                var provinces = spatial.GetProperty("provinces").EnumerateArray().Select(p => p.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (spatial.GetProperty("version").GetString() != context.SpatialVersion || !provinces.SetEquals(context.Provinces))
                    return "Routing province coverage/version differs from the exact development spatial evidence used for screening.";
            }
            else if (source.RootElement.GetProperty("review").GetProperty("version").GetString() != context.SpatialVersion)
                return "Routing province coverage must bind to the exact trusted case/parcel evidence review version used for screening.";
            return null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        { return "Routing requires the screening's complete spatial source/version and province coverage binding."; }
    }

    public static IReadOnlyList<WorkflowStage> Build(RoutingPolicyDto policy, string binding,
        IReadOnlyDictionary<string, string> facts)
    {
        var configured = policy.ProjectRouting ?? throw new InvalidOperationException("Project routing context is unavailable.");
        // A policy that carries a reviewed rule set is driven by it. A policy without one keeps the original dataset behaviour,
        // so policies already published are unchanged.
        var rules = configured.RuleSet is { } ruleSet ? RoutingRuleEngine.Evaluate(ruleSet, facts) : null;
        var context = rules is null ? ResolveDatasetContext(configured, facts) : ApplyRules(configured, rules, facts);
        if (string.IsNullOrWhiteSpace(context.SourceReference) || string.IsNullOrWhiteSpace(context.Version) ||
            string.IsNullOrWhiteSpace(context.SpatialVersion) || context.Provinces.Count == 0 ||
            context.Provinces.Any(string.IsNullOrWhiteSpace) || context.Provinces.Distinct(StringComparer.OrdinalIgnoreCase).Count() != context.Provinces.Count)
            throw new InvalidOperationException("Versioned province coverage is incomplete or ambiguous.");
        if (context.SelectedDepartmentReasons.Any(x => string.IsNullOrWhiteSpace(x.Value) || !policy.Institutions.Contains(x.Key)))
            throw new InvalidOperationException("Selected departments need explicit reasons and membership in the configured extensible pool.");
        if (MandatorySequence.Any(code => !policy.Institutions.Contains(code, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidOperationException("The routing policy must include every mandatory institution in the configured sequence.");
        var stages = new List<WorkflowStage>();
        // IDs stay stable across governed department additions; full input binding remains on the plan.
        WorkflowStageId Id(string code) => new(new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(binding + ":" + code)).AsSpan(0, 16)));
        WorkflowStage Add(string code, string institution, string cap, IEnumerable<WorkflowStageId> deps, string why, bool final = false)
        {
            var stage = new WorkflowStage(Id(code), new(code), new(institution), final ? WorkflowStageType.FinalDecision : WorkflowStageType.Review,
                cap, new("USER_PROJECT_WORKFLOW"), why, null, final, deps);
            stages.Add(stage); return stage;
        }
        facts.TryGetValue("divisional_secretariat_division", out var verifiedDsArea);
        var dsExplanation = string.IsNullOrWhiteSpace(verifiedDsArea)
            ? "Mandatory Divisional Secretariat review is the first workflow stage."
            : $"Mandatory Divisional Secretariat review is the first workflow stage. Verified DS area={verifiedDsArea}.";
        var ds = Add("DS", "DS", policy.DivisionalCapability, Array.Empty<WorkflowStageId>(), dsExplanation);
        var external = context.SelectedDepartmentReasons.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => Add("EXTERNAL_" + x.Key, x.Key, policy.StandardCapability, new[] { ds.Id }, x.Value)).ToList();
        var afterExternal = external.Count > 0 ? external.Select(s => s.Id) : new[] { ds.Id };
        var survey = Add("SURVEY", "SURVEY_DEPARTMENT", "SurveyReviewer", afterExternal,
            "Mandatory Survey Department review follows DS and all applicable external-agency reviews.");
        var interProvincialByRule = rules?.Added.ContainsKey(InterProvincialCode) == true;
        var single = !interProvincialByRule && context.Provinces.Count == 1;
        var regional = single ? "PROVINCIAL_LC" : "INTER_PROVINCIAL_LC";
        var province = Add(regional, regional, "ProvincialReviewer", new[] { survey.Id },
            (single ? "DS and every configured external review must complete before the provincial land commissioner review." : "DS and every configured external review must complete before the inter-provincial land commissioner review.")
            + (interProvincialByRule ? " " + CauseText(rules!.Added[InterProvincialCode]) : ""));
        var valuation = Add("VALUATION", "VALUATION_DEPARTMENT", "ValuationReviewer", new[] { province.Id },
            "Mandatory Valuation Department review follows the applicable provincial land commissioner stage.");
        var lcgd = Add("LCGD", "LCGD", "LandCommissionerGeneralReviewer", new[] { valuation.Id },
            "Mandatory Land Commissioner General's Department review follows valuation.");
        var ministry = Add("MINISTRY", "MINISTRY_OF_LANDS", "MinistryReviewer", new[] { lcgd.Id },
            "Mandatory Ministry of Lands review follows the Land Commissioner General's Department.");
        // Without a rule set the Minister of Lands is the final decision, as before. With one, up to 50 acres ends with the
        // Minister and more than 50 acres ends with Cabinet. If the extent cannot be read, the standing Minister stage is
        // kept and no Cabinet stage is invented.
        var cabinet = rules?.Added.ContainsKey(CabinetCode) == true;
        var minister = rules is null || !cabinet || rules.Added.ContainsKey(MinisterCode);
        var last = ministry;
        if (minister)
        {
            var why = "Mandatory Minister of Lands final decision follows Ministry review.";
            if (rules is not null && rules.Added.TryGetValue(MinisterCode, out var ministerCauses)) why += " " + CauseText(ministerCauses);
            else if (rules is not null && rules.ExtentAcres is null)
                why += " The land extent could not be read from the verified facts, so this standing approval is kept and no Cabinet stage is added.";
            last = Add("MINISTER", MinisterCode, "MinisterReviewer", new[] { ministry.Id }, why, !cabinet);
        }
        if (cabinet)
        {
            if (!policy.Institutions.Contains(CabinetCode, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("The routing policy adds Cabinet approval but does not list the Cabinet institution.");
            // Cabinet approval is recorded by the Minister's office, so it uses the existing Minister capability.
            Add("CABINET", CabinetCode, "MinisterReviewer", new[] { last.Id },
                $"Cabinet approval follows {(minister ? "Minister of Lands" : "Ministry of Lands")} review. {CauseText(rules!.Added[CabinetCode])}", true);
        }
        return stages;
    }

    private static ProjectRoutingContext ResolveDatasetContext(ProjectRoutingContext context,
        IReadOnlyDictionary<string, string> facts)
    {
        var dataset = context.DistrictLandUseDataset;
        if (dataset is null) return context;
        if (string.IsNullOrWhiteSpace(dataset.SourceReference) || string.IsNullOrWhiteSpace(dataset.Version)
            || (dataset.Districts.Count == 0 && (dataset.LocalAreas is null || dataset.LocalAreas.Count == 0)))
            throw new InvalidOperationException("The district/land-use routing dataset has no complete versioned source binding.");
        if (!facts.TryGetValue("district", out var district) || string.IsNullOrWhiteSpace(district))
            throw new InvalidOperationException("A verified district is required for district/land-use routing.");
        if (!facts.TryGetValue("proposed_land_use", out var landUse) || string.IsNullOrWhiteSpace(landUse))
            throw new InvalidOperationException("A verified proposed land use is required for district/land-use routing.");

        if (dataset.LocalAreas is { Count: > 0 })
            return ResolveLocalAreaContext(context, dataset, facts, district, landUse);

        var districtMatches = dataset.Districts.Where(row => ValuesMatch(district, row.District, row.DistrictAliases)).ToList();
        if (districtMatches.Count != 1)
            throw new InvalidOperationException(districtMatches.Count == 0
                ? "The verified district is not covered by the configured district/land-use dataset."
                : "The verified district is ambiguous in the configured district/land-use dataset.");
        var selected = districtMatches[0];
        var landUseMatches = selected.LandUseAliases
            .Where(entry => ValuesMatch(landUse, entry.Key, entry.Value)).Select(entry => entry.Key).ToList();
        if (landUseMatches.Count != 1)
            throw new InvalidOperationException(landUseMatches.Count == 0
                ? "The verified proposed land use is not supported for the verified district."
                : "The verified proposed land use is ambiguous in the district/land-use dataset.");

        var reasons = selected.ExternalInstitutionReasons.ToDictionary(x => x.Key,
            x => $"{x.Value} Dataset match: district={selected.District}; land use={landUseMatches[0]}; source={dataset.SourceReference}; version={dataset.Version}.",
            StringComparer.OrdinalIgnoreCase);
        if (dataset.LandUseInstitutionReasons is not null
            && dataset.LandUseInstitutionReasons.TryGetValue(landUseMatches[0], out var landUseInstitutions))
            foreach (var institution in landUseInstitutions)
                reasons[institution.Key] = $"{institution.Value} Dataset match: district={selected.District}; land use={landUseMatches[0]}; source={dataset.SourceReference}; version={dataset.Version}.";
        return context with { Provinces = [selected.Province], SelectedDepartmentReasons = reasons };
    }

    private static ProjectRoutingContext ResolveLocalAreaContext(ProjectRoutingContext context,
        DistrictLandUseRoutingDataset dataset, IReadOnlyDictionary<string, string> facts, string district, string landUse)
    {
        if (!facts.TryGetValue("divisional_secretariat_division", out var dsArea) || string.IsNullOrWhiteSpace(dsArea))
            throw new InvalidOperationException("A verified Divisional Secretariat division is required for local-area routing.");
        if (!ValuesMatch(district, "Puttalam", ["පුත්තලම"]))
            return ResolveBaseRouteOutsideLocalCoverage(context, dataset, district, dsArea, landUse);
        facts.TryGetValue("land_location", out var location);

        var rows = dataset.LocalAreas!;
        var locationMatches = string.IsNullOrWhiteSpace(location) ? [] : rows
            .Where(row => ContainsValue(location, row.LocalArea, row.LocalAreaAliases)).ToList();
        if (locationMatches.Count > 1)
            throw new InvalidOperationException("The verified land location is ambiguous in the configured local-area dataset.");

        LocalAreaLandUseRoutingRule selected;
        if (locationMatches.Count == 1)
        {
            selected = locationMatches[0];
            if (!ValuesMatch(dsArea, selected.DsAreaName, selected.DsAreaAliases))
                throw new InvalidOperationException("The verified land location and Divisional Secretariat division do not match the same dataset record.");
        }
        else
        {
            var fallbacks = rows.Where(row => row.IsDsFallback && ValuesMatch(dsArea, row.DsAreaName, row.DsAreaAliases)).ToList();
            if (fallbacks.Count != 1)
                throw new InvalidOperationException("The verified land location is not covered and no unambiguous DS-area fallback exists in the configured dataset.");
            selected = fallbacks[0];
        }

        var landUseMatches = selected.LandUseAliases
            .Where(entry => ContainsValue(landUse, entry.Key, entry.Value)).Select(entry => entry.Key).ToList();
        if (landUseMatches.Count != 1)
            throw new InvalidOperationException(landUseMatches.Count == 0
                ? "The verified proposed land use is not supported for the resolved local area."
                : "The verified proposed land use is ambiguous in the configured local-area dataset.");

        var match = $"Dataset match: local area={selected.LocalArea}; DS area={selected.DsAreaName}; land use={landUseMatches[0]}; source={dataset.SourceReference}; version={dataset.Version}.";
        var reasons = selected.ExternalInstitutionReasons.ToDictionary(x => x.Key, x => $"{x.Value} {match}", StringComparer.OrdinalIgnoreCase);
        if (dataset.LandUseInstitutionReasons is not null
            && dataset.LandUseInstitutionReasons.TryGetValue(landUseMatches[0], out var landUseInstitutions))
            foreach (var institution in landUseInstitutions)
                reasons[institution.Key] = $"{institution.Value} {match}";
        return context with { Provinces = [selected.Province], SelectedDepartmentReasons = reasons };
    }

    private static ProjectRoutingContext ResolveBaseRouteOutsideLocalCoverage(ProjectRoutingContext context,
        DistrictLandUseRoutingDataset dataset, string district, string dsArea, string landUse)
    {
        // The supplied local-area spreadsheet only establishes location signals for Puttalam.
        // Outside that coverage the mandatory route still applies, but location/parcel agencies
        // must not be invented. Only a globally configured land-use rule may add an agency.
        var landUseMatches = dataset.LocalAreas!
            .SelectMany(row => row.LandUseAliases)
            .Where(entry => ContainsValue(landUse, entry.Key, entry.Value))
            .Select(entry => entry.Key)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var reasons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (landUseMatches.Count == 1 && dataset.LandUseInstitutionReasons is not null
            && dataset.LandUseInstitutionReasons.TryGetValue(landUseMatches[0], out var institutions))
        {
            foreach (var institution in institutions)
                reasons[institution.Key] = $"{institution.Value} Verified land use={landUseMatches[0]}. " +
                    $"District={district} and DS area={dsArea} are outside the local overlay coverage of {dataset.SourceReference}; no location-based agency was inferred.";
        }

        // One verified district follows the single-province branch. The district is retained as
        // the provenance token; the graph uses this collection only for one-versus-many routing.
        return context with { Provinces = [district], SelectedDepartmentReasons = reasons };
    }

    private static bool ValuesMatch(string actual, string canonical, IEnumerable<string> aliases) =>
        string.Equals(Normalize(actual), Normalize(canonical), StringComparison.Ordinal)
        || aliases.Any(alias => string.Equals(Normalize(actual), Normalize(alias), StringComparison.Ordinal));

    internal static bool ContainsValue(string actual, string canonical, IEnumerable<string> aliases)
    {
        var value = Normalize(actual);
        return new[] { canonical }.Concat(aliases).Select(Normalize)
            .Any(candidate => candidate.Length > 1 && value.Contains(candidate, StringComparison.Ordinal));
    }

    internal static string Normalize(string value) => string.Concat(value.Normalize(NormalizationForm.FormKC)
        .Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format))
        .ToLowerInvariant();
}
