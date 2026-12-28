namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Mappings;

/// <summary>Why an institution is on the plan: the rule that added it and the reason that rule gives.</summary>
public sealed record RuleCause(string RuleId, string Note);

/// <summary>A rule that did not apply. <c>Inactive</c> rules are switched off in the file; the others lacked an input for this case.</summary>
public sealed record RuleSkip(string RuleId, string Reason, bool Inactive);

public sealed record RuleEvaluation(
    IReadOnlyDictionary<string, IReadOnlyList<RuleCause>> Added,
    IReadOnlySet<string> Replaced,
    IReadOnlyList<string> AddedEvidence,
    IReadOnlyList<string> MatchedRuleIds,
    IReadOnlyList<RuleSkip> Skipped,
    string? Province,
    decimal? ExtentAcres,
    IReadOnlyList<string> LandUseCategories,
    IReadOnlyList<string> ApplicantCategories,
    IReadOnlyDictionary<string, IReadOnlyList<RuleCause>>? Suggested = null);

/// <summary>
/// Applies a reviewed rule set to the verified facts of one case. Every matching rule applies; rules only add.
/// A rule that is inactive, or whose input is not available for the case, is skipped and never blocks the plan.
/// The one thing that blocks is a Divisional Secretariat division, district and province that disagree.
/// Nothing is guessed: a value that cannot be read leaves the rules that need it unevaluated.
/// </summary>
public static class RoutingRuleEngine
{
    public const decimal HectaresPerAcre = 0.40468564224m;
    public const string FlagPrefix = "flag.";
    public const string InterProvincialFlag = "flag.inter_provincial";
    public const string ModeAuto = "auto";
    public const string ModeSuggest = "suggest";

    private enum Outcome { Unavailable, False, True }

    public static RuleEvaluation Evaluate(RoutingRuleSet ruleSet, IReadOnlyDictionary<string, string> verifiedFacts)
    {
        var facts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var fact in verifiedFacts)
            if (!string.IsNullOrWhiteSpace(fact.Value)) facts[fact.Key] = fact.Value.Trim();

        var acres = ExtentInAcres(facts);
        var landUse = facts.TryGetValue("proposed_land_use", out var landUseText) ? Categories(landUseText, ruleSet.LandUseCategories) : null;
        var applicant = facts.TryGetValue("applicant_type", out var applicantText) ? Categories(applicantText, ruleSet.ApplicantCategories) : null;
        var province = CheckGeography(ruleSet.Geography, facts);

        // Derived flag (development assumption, pending owner confirmation): flag.inter_provincial is true when the verified location
        // names land in more than one province. A flag supplied as a verified fact is respected; this never overrides it. When the
        // answer cannot be read, no flag is set, so the rule does not trigger, and the reason is shown for the skipped rule.
        string? interProvincialUnknown = null;
        if (!facts.ContainsKey(InterProvincialFlag))
        {
            var (spans, why) = DeriveInterProvincial(ruleSet.Geography, facts);
            if (spans is { } known) facts[InterProvincialFlag] = known ? "true" : "false";
            else interProvincialUnknown = why;
        }

        var added = new Dictionary<string, List<RuleCause>>(StringComparer.OrdinalIgnoreCase);
        var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var evidence = new List<string>();
        var matched = new List<string>();
        var skipped = new List<RuleSkip>();
        var suggested = new Dictionary<string, List<RuleCause>>(StringComparer.OrdinalIgnoreCase);

        foreach (var rule in ruleSet.Rules)
        {
            if (!rule.Active)
            {
                skipped.Add(new(rule.Id, string.IsNullOrWhiteSpace(rule.InactiveReason) ? "Switched off in the rule file." : rule.InactiveReason!, true));
                continue;
            }
            var outcomes = rule.When.Select(entry => (entry.Key, Outcome: Test(entry.Key, entry.Value, facts, acres, landUse, applicant))).ToList();
            if (outcomes.Any(o => o.Outcome == Outcome.False)) continue;
            var missing = outcomes.Where(o => o.Outcome == Outcome.Unavailable).Select(o => o.Key).ToList();
            if (missing.Count > 0)
            {
                skipped.Add(new(rule.Id, interProvincialUnknown is not null && missing.Contains(InterProvincialFlag)
                    ? $"Not evaluated for this case: it is not known whether the land spans more than one province ({interProvincialUnknown}). The Provincial Land Commissioner stage is kept."
                    : $"Not evaluated for this case: no usable value for {string.Join(", ", missing)}.", false));
                continue;
            }
            if (string.Equals(rule.Mode, ModeSuggest, StringComparison.OrdinalIgnoreCase))
            {
                // A suggestion is only offered to the DS. It never joins the plan, its stages or its fingerprint.
                foreach (var code in rule.Add)
                {
                    if (!suggested.TryGetValue(code, out var offered)) suggested[code] = offered = [];
                    offered.Add(new(rule.Id, rule.Note));
                }
                continue;
            }
            matched.Add(rule.Id);
            foreach (var code in rule.Add)
            {
                if (!added.TryGetValue(code, out var causes)) added[code] = causes = [];
                causes.Add(new(rule.Id, rule.Note));
            }
            foreach (var code in rule.Replaces ?? []) replaced.Add(code);
            foreach (var item in rule.AddEvidence ?? [])
                if (!evidence.Contains(item, StringComparer.OrdinalIgnoreCase)) evidence.Add(item);
        }

        return new(added.ToDictionary(x => x.Key, x => (IReadOnlyList<RuleCause>)x.Value, StringComparer.OrdinalIgnoreCase),
            replaced, evidence, matched, skipped, province, acres, landUse ?? [], applicant ?? [],
            suggested.ToDictionary(x => x.Key, x => (IReadOnlyList<RuleCause>)x.Value, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Extent in acres from the verified extent and unit, or null when it cannot be read without guessing.</summary>
    public static decimal? ExtentInAcres(IReadOnlyDictionary<string, string> facts)
    {
        string? Get(string key) => facts.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)).Value;
        var hectares = LandExtentNormalizer.TryNormalizeToHectares(Get("land_extent"), Get("land_extent_unit"));
        return hectares is null ? null : hectares.Value / HectaresPerAcre;
    }

    private static IReadOnlyList<string> Categories(string text, IReadOnlyDictionary<string, IReadOnlyList<string>> map) =>
        map.Where(entry => entry.Value.Any(alias => ProjectWorkflowGraph.ContainsValue(text, alias, [])))
            .Select(entry => entry.Key).ToList();

    private static Outcome Test(string key, RoutingCondition condition, IReadOnlyDictionary<string, string> facts,
        decimal? acres, IReadOnlyList<string>? landUse, IReadOnlyList<string>? applicant)
    {
        switch (key)
        {
            case "land_use": return Any(landUse, condition);
            case "applicant_category": return Any(applicant, condition);
            case "extent_acres":
                if (acres is null) return Outcome.Unavailable;
                var value = acres.Value;
                var ok = (condition.Gt is null || value > condition.Gt) && (condition.Gte is null || value >= condition.Gte)
                    && (condition.Lt is null || value < condition.Lt) && (condition.Lte is null || value <= condition.Lte);
                return ok ? Outcome.True : Outcome.False;
        }
        if (!facts.TryGetValue(key, out var text)) return Outcome.Unavailable;
        if (key.StartsWith(FlagPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var ticked = string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
            return condition.Is is null || condition.Is == ticked ? Outcome.True : Outcome.False;
        }
        var administrative = key is "district" or "divisional_secretariat_division";
        bool Same(string a, string b) => administrative
            ? string.Equals(StripAdministrativeWords(ProjectWorkflowGraph.Normalize(a)), StripAdministrativeWords(ProjectWorkflowGraph.Normalize(b)), StringComparison.Ordinal)
            : string.Equals(ProjectWorkflowGraph.Normalize(a), ProjectWorkflowGraph.Normalize(b), StringComparison.Ordinal);
        if (condition.AnyOf is { Count: > 0 } anyOf && !anyOf.Any(candidate => Same(text, candidate))) return Outcome.False;
        if (condition.Contains is { Count: > 0 } contains && !contains.Any(candidate => ProjectWorkflowGraph.ContainsValue(text, candidate, []))) return Outcome.False;
        return Outcome.True;
    }

    private static Outcome Any(IReadOnlyList<string>? detected, RoutingCondition condition)
    {
        if (detected is null) return Outcome.Unavailable;
        if (condition.AnyOf is not { Count: > 0 } wanted) return detected.Count > 0 ? Outcome.True : Outcome.False;
        return detected.Any(category => wanted.Contains(category, StringComparer.OrdinalIgnoreCase)) ? Outcome.True : Outcome.False;
    }

    private static IEnumerable<string> SplitNames(string text) => text.Replace(" and ", ",", StringComparison.OrdinalIgnoreCase).Split(LocationSeparators,
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private static bool IsMultiValued(string? text) => text is not null && SplitNames(text).Skip(1).Any();

    private static readonly char[] LocationSeparators = [',', ';', '/', '&', '|'];

    /// <summary>
    /// Whether the verified location names land in more than one province. Development assumption, pending owner confirmation:
    /// the verified district and Divisional Secretariat division facts list several names (separated by comma, semicolon, slash,
    /// ampersand or "and") when the land spans several areas, and every name is looked up in the administrative-divisions reference.
    /// Returns null, with the reason, when the answer cannot be read: no reference, no district, or a name the reference does not know.
    /// Nothing is guessed and nothing is fuzzy-matched. The confirmed parcel is not used here: plan generation has no parcel data.
    /// </summary>
    public static (bool? Spans, string Why) DeriveInterProvincial(RoutingGeography? geography, IReadOnlyDictionary<string, string> facts)
    {
        if (geography is null || geography.DistrictProvince.Count == 0)
            return (null, "no administrative-divisions reference is available");
        if (!facts.TryGetValue("district", out var districtText) || string.IsNullOrWhiteSpace(districtText))
            return (null, "no verified district");
        var provinces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in SplitNames(districtText))
        {
            string? found = null;
            foreach (var entry in geography.DistrictProvince)
            {
                var candidates = new[] { entry.Key }.Concat(geography.DistrictAliases is not null && geography.DistrictAliases.TryGetValue(entry.Key, out var aliases) ? aliases : []);
                if (candidates.Any(candidate => SameAdministrative(name, candidate))) { found = entry.Value; break; }
            }
            if (found is null) return (null, $"the district '{name}' is not in the administrative-divisions reference");
            provinces.Add(found);
        }
        if (provinces.Count == 0) return (null, "no verified district");
        if (geography.DsDivisions is { Count: > 0 } divisions && facts.TryGetValue("divisional_secretariat_division", out var dsText) && !string.IsNullOrWhiteSpace(dsText))
        {
            foreach (var name in SplitNames(dsText))
            {
                var matches = divisions.Where(d => new[] { d.Name }.Concat(d.Aliases).Any(candidate => SameAdministrative(name, candidate)))
                    .Select(d => geography.DistrictProvince.TryGetValue(d.District, out var province) ? province : null).Where(p => p is not null).Select(p => p!)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (matches.Count == 0) return (null, $"the Divisional Secretariat division '{name}' is not in the administrative-divisions reference");
                if (matches.Any(provinces.Contains)) continue;
                if (matches.Count == 1) provinces.Add(matches[0]);
                else return (null, $"the Divisional Secretariat division '{name}' exists in more than one province");
            }
        }
        return (provinces.Count > 1, provinces.Count > 1 ? $"land in {string.Join(" and ", provinces.OrderBy(p => p, StringComparer.Ordinal))} provinces" : "all verified areas are in one province");
    }

    /// <summary>
    /// The verified district, Divisional Secretariat division and (when it exists) province must agree. This blocks only
    /// when the file knows the division and the facts say it is somewhere else; an unknown name is simply not checked.
    /// </summary>
    private static string? CheckGeography(RoutingGeography? geography, IReadOnlyDictionary<string, string> facts)
    {
        facts.TryGetValue("district", out var districtText);
        // Several named areas mean the land spans areas (see DeriveInterProvincial). One district, one DS division and one province
        // cannot disagree then, so the single-area agreement check is not applied.
        facts.TryGetValue("divisional_secretariat_division", out var dsNames);
        if (IsMultiValued(districtText) || IsMultiValued(dsNames)) return null;
        string? province = null, canonicalDistrict = null;
        if (geography is not null && districtText is not null)
        {
            foreach (var entry in geography.DistrictProvince)
            {
                var names = new[] { entry.Key }.Concat(geography.DistrictAliases is not null && geography.DistrictAliases.TryGetValue(entry.Key, out var aliases) ? aliases : []);
                if (names.Any(name => SameAdministrative(districtText, name))) { canonicalDistrict = entry.Key; province = entry.Value; break; }
            }
        }
        if (geography is not null && canonicalDistrict is not null && facts.TryGetValue("province", out var provinceText)
            && !SameAdministrative(provinceText, province!))
            throw new InvalidOperationException($"The verified province '{provinceText}' does not match the district: {canonicalDistrict} district is in {province} Province. "
                + "Correct the province or the district, then generate the workflow again.");
        if (geography?.DsDivisions is { Count: > 0 } divisions && districtText is not null && facts.TryGetValue("divisional_secretariat_division", out var dsText))
        {
            bool InVerifiedDistrict(RoutingDsDivision d) => SameAdministrative(districtText, d.District)
                || (geography.DistrictAliases is not null && geography.DistrictAliases.TryGetValue(d.District, out var districtAliases)
                    && districtAliases.Any(alias => SameAdministrative(districtText, alias)));
            // A name can exist in more than one district, so the check only fails when NO division of that name is in the verified district.
            var named = divisions.Where(d => new[] { d.Name }.Concat(d.Aliases).Any(name => SameAdministrative(dsText, name))).ToList();
            var inDistrict = named.Where(InVerifiedDistrict).ToList();
            if (named.Count > 0 && inDistrict.Count == 0)
                throw new InvalidOperationException($"The verified Divisional Secretariat division '{dsText}' belongs to {string.Join(" or ", named.Select(d => d.District).Distinct())} district, "
                    + $"but the verified district is '{districtText}'. Correct the district or the Divisional Secretariat division, then generate the workflow again.");
            CheckGnDivision(facts, divisions, named, inDistrict, dsText);
        }
        return province;
    }

    /// <summary>
    /// When a Grama Niladhari division is verified it must belong to the verified Divisional Secretariat division. A name the
    /// reference data does not know, or a case with no GN division fact, is simply not checked: there is no GN division field today.
    /// </summary>
    private static void CheckGnDivision(IReadOnlyDictionary<string, string> facts, IReadOnlyList<RoutingDsDivision> divisions,
        IReadOnlyList<RoutingDsDivision> named, IReadOnlyList<RoutingDsDivision> inDistrict, string dsText)
    {
        if (!(facts.TryGetValue("gn_division", out var gnText) || facts.TryGetValue("grama_niladhari_division", out gnText))) return;
        if (inDistrict.Count == 0 || inDistrict.Any(d => d.GnDivisions is not { Count: > 0 })) return;
        bool Holds(RoutingDsDivision d) => d.GnDivisions!.Any(name => SameAdministrative(gnText, name));
        if (inDistrict.Any(Holds)) return;
        var elsewhere = divisions.Where(d => d.GnDivisions is { Count: > 0 } && !inDistrict.Contains(d) && Holds(d)).Take(3).ToList();
        if (elsewhere.Count == 0) return;
        throw new InvalidOperationException($"The verified Grama Niladhari division '{gnText}' is not in the verified Divisional Secretariat division '{dsText}'. "
            + $"It belongs to {string.Join(" or ", elsewhere.Select(d => $"{d.Name} ({d.District} district)"))}. "
            + "Correct the Grama Niladhari division or the Divisional Secretariat division, then generate the workflow again.");
    }

    private static bool SameAdministrative(string a, string b) =>
        string.Equals(StripAdministrativeWords(ProjectWorkflowGraph.Normalize(a)), StripAdministrativeWords(ProjectWorkflowGraph.Normalize(b)), StringComparison.Ordinal);

    // "Puttalam District", "Chilaw DS Division" and "North Western Province" mean the same place as "Puttalam", "Chilaw" and "North Western".
    private static readonly string[] AdministrativeSuffixes = ["divisionalsecretariat", "dsdivision", "district", "division", "province", "ds"];
    private static string StripAdministrativeWords(string normalized)
    {
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var suffix in AdministrativeSuffixes)
                if (normalized.Length - suffix.Length >= 3 && normalized.EndsWith(suffix, StringComparison.Ordinal))
                { normalized = normalized[..^suffix.Length]; changed = true; }
        }
        return normalized;
    }
}
