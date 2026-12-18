namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>
/// Matches a policy against preserved verified fact values.  Aliases are an explicit,
/// versioned policy concern; this class never changes the fact snapshot or guesses a value.
/// </summary>
public static class RoutingPolicyApplicability
{
    public static bool Matches(RoutingPolicyDto policy, IReadOnlyDictionary<string, string> facts)
    {
        if (policy.ApplicableFacts.Count == 0) return false;

        return policy.ApplicableFacts.All(requirement =>
        {
            if (!facts.TryGetValue(requirement.Key, out var actual) || string.IsNullOrWhiteSpace(actual)) return false;
            if (requirement.Value == "*") return true;
            if (string.Equals(actual.Trim(), requirement.Value.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            return policy.FactValueAliases is not null
                && policy.FactValueAliases.TryGetValue(requirement.Key, out var aliases)
                && aliases.Any(alias => string.Equals(actual.Trim(), alias.Trim(), StringComparison.OrdinalIgnoreCase));
        });
    }
}
