namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>
/// Combines a reviewed rule set with the routing policy that is published to the database. The result is a NEW policy
/// version (routing versions are append-only), so published policies are never overwritten. Everything is checked here
/// so a typo in the rule file stops the provisioning command instead of surfacing at plan time.
/// </summary>
public static class RoutingRuleSetMerger
{
    private static readonly string[] NumberOperatorKeys = ["extent_acres"];

    public static RoutingPolicyDto Apply(RoutingPolicyDto policy, RoutingRuleSet rules)
    {
        var routing = policy.ProjectRouting ?? throw new ArgumentException("The routing policy has no project routing section to attach rules to.");
        Require(rules.Identifier, "The rule set needs an identifier.");
        Require(rules.Version, "The rule set needs a version.");
        Require(rules.SourceReference, "The rule set needs a source reference.");
        if (rules.Rules.Count == 0) throw new ArgumentException("The rule set has no rules.");

        var newCodes = new List<string>();
        foreach (var institution in rules.NewInstitutions)
        {
            Require(institution.Code, "A new institution needs a code.");
            Require(institution.Name, $"New institution {institution.Code} needs a name.");
            if (institution.Code.Any(char.IsWhiteSpace) || institution.Code != institution.Code.ToUpperInvariant())
                throw new ArgumentException($"Institution code '{institution.Code}' must be upper case with no spaces.");
            if (policy.Institutions.Contains(institution.Code, StringComparer.OrdinalIgnoreCase) || newCodes.Contains(institution.Code, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException($"Institution code '{institution.Code}' already exists, so it must not be listed as new.");
            newCodes.Add(institution.Code);
        }
        var institutions = policy.Institutions.Concat(newCodes).ToList();
        bool Known(string code) => institutions.Contains(code, StringComparer.OrdinalIgnoreCase);

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules.Rules)
        {
            Require(rule.Id, "Every rule needs an id.");
            if (!ids.Add(rule.Id)) throw new ArgumentException($"Rule id '{rule.Id}' is used twice.");
            Require(rule.Note, $"Rule {rule.Id} needs a note that explains why it applies.");
            if (!rule.Active && string.IsNullOrWhiteSpace(rule.InactiveReason))
                throw new ArgumentException($"Rule {rule.Id} is inactive and must say why.");
            var suggest = string.Equals(rule.Mode, RoutingRuleEngine.ModeSuggest, StringComparison.OrdinalIgnoreCase);
            if (!suggest && !string.Equals(rule.Mode, RoutingRuleEngine.ModeAuto, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Rule {rule.Id} has mode '{rule.Mode}'. Use 'auto' or 'suggest'.");
            if (suggest)
            {
                if (rule.Add.Count == 0 && rule.Active) throw new ArgumentException($"Suggestion rule {rule.Id} suggests nothing.");
                if ((rule.Replaces?.Count ?? 0) > 0 || (rule.AddEvidence?.Count ?? 0) > 0)
                    throw new ArgumentException($"Suggestion rule {rule.Id} may only suggest institutions; it cannot replace a stage or add evidence.");
                foreach (var code in rule.Add)
                    if (ProjectWorkflowGraph.IsReservedStage(code))
                        throw new ArgumentException($"Suggestion rule {rule.Id} names '{code}', which is a mandatory or final stage and cannot be added as an external department.");
            }
            if (rule.Active && rule.Add.Count == 0 && (rule.AddEvidence?.Count ?? 0) == 0)
                throw new ArgumentException($"Rule {rule.Id} is active but adds nothing.");
            foreach (var code in rule.Add.Concat(rule.Replaces ?? []))
                if (!Known(code)) throw new ArgumentException($"Rule {rule.Id} names institution '{code}', which is not in the routing policy or the new institution list.");
            foreach (var (key, condition) in rule.When)
            {
                if (key == "land_use" && condition.AnyOf is not null)
                    foreach (var category in condition.AnyOf)
                        if (!rules.LandUseCategories.ContainsKey(category)) throw new ArgumentException($"Rule {rule.Id} uses land use category '{category}', which is not defined.");
                if (key == "applicant_category" && condition.AnyOf is not null)
                    foreach (var category in condition.AnyOf)
                        if (!rules.ApplicantCategories.ContainsKey(category)) throw new ArgumentException($"Rule {rule.Id} uses applicant category '{category}', which is not defined.");
                var hasNumber = condition.Gt is not null || condition.Gte is not null || condition.Lt is not null || condition.Lte is not null;
                if (hasNumber && !NumberOperatorKeys.Contains(key)) throw new ArgumentException($"Rule {rule.Id} compares numbers on '{key}', which is not a number.");
                if (key.StartsWith(RoutingRuleEngine.FlagPrefix, StringComparison.OrdinalIgnoreCase) && condition.Is is null)
                    throw new ArgumentException($"Rule {rule.Id} uses flag '{key}' and must say whether it is ticked (is: true).");
            }
        }
        if (rules.Geography?.Source is null || rules.Geography.DsDivisions is not { Count: > 0 })
            throw new ArgumentException("The rule set has no geography. Pass the geography reference file when publishing, so the area check can run and the data source is recorded.");
        if (rules.Geography is { DsDivisions: { Count: > 0 } divisions } geography)
            foreach (var division in divisions)
                if (!geography.DistrictProvince.ContainsKey(division.District))
                    throw new ArgumentException($"Divisional Secretariat division '{division.Name}' names district '{division.District}', which has no province in the file.");

        var merged = routing with
        {
            Version = $"{routing.Version} + rules {rules.Version}",
            // The Puttalam local-area overlay is now expressed as rules, so the code no longer needs a per-district special case.
            DistrictLandUseDataset = null,
            RuleSet = rules,
        };
        return policy with
        {
            // Same identifier on purpose: the planner treats two identifiers that both match as ambiguous.
            Version = $"{policy.Version}-rules-{rules.Version}",
            SourceReference = $"{policy.SourceReference}; rule set {rules.Identifier} {rules.Version} ({rules.SourceReference})",
            EffectiveFrom = rules.EffectiveFrom > policy.EffectiveFrom ? rules.EffectiveFrom : policy.EffectiveFrom,
            Institutions = institutions,
            ProjectRouting = merged,
        };
    }

    private static void Require(string? value, string message)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException(message);
    }
}
