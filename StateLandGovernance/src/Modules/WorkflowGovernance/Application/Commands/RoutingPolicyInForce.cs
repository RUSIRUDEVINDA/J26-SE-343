namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>Which version of one routing policy is in force. The same rule the planner applies when it picks a policy: among the versions
/// that are effective now, the newest EffectiveFrom wins and, on a tie, the highest version string. Older versions that were never end-dated
/// therefore stay history; they no longer make the policy "ambiguous" at execution start.</summary>
public static class RoutingPolicyInForce
{
    public static RoutingPolicyDto? For(IEnumerable<RoutingPolicyDto> policies, string identifier, DateTime now) =>
        policies.Where(p => string.Equals(p.Identifier, identifier, StringComparison.Ordinal)
                && p.EffectiveFrom <= now && (!p.EffectiveUntil.HasValue || p.EffectiveUntil > now))
            .OrderByDescending(p => p.EffectiveFrom).ThenByDescending(p => p.Version, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
}

/// <summary>Development assumption, pending owner confirmation. A routing policy whose province/area dataset is a labelled development
/// dataset may be used for a case whose screening carries no development spatial mock (a real C1 parcel, or "not covered by C1").
/// Off unless explicitly enabled; the execution still reports the routing as development data.</summary>
public sealed record RoutingProvenanceOptions(bool AllowDevelopmentDataset = false);
