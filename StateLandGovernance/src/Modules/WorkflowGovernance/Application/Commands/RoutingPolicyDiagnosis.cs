namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>
/// Explains, in plain language, why no routing policy could be selected for a verified snapshot.
/// It only describes the outcome of <see cref="RoutingPolicyApplicability.Matches"/>; it never
/// decides it. Selection behaviour is unchanged, and the per-key value check below calls
/// <c>Matches</c> itself rather than restating its rules, so the two can never drift apart.
/// Only fact KEYS are ever named, never fact values.
/// </summary>
public static class RoutingPolicyDiagnosis
{
    public const string Generic = "Routing rules not configured for this verified snapshot.";

    /// <param name="policies">Every routing policy the store returned, before any filtering.</param>
    /// <param name="facts">The effective verified facts of the current snapshot, keyed by fact code.</param>
    /// <param name="now">The planner's clock; the same instant used for the effectiveness filter.</param>
    public static IReadOnlyList<string> Explain(
        IReadOnlyList<RoutingPolicyDto> policies, IReadOnlyDictionary<string, string> facts, DateTime now)
    {
        // (a) no approved routing policy exists at all
        if (policies.Count == 0)
            return ["No approved routing policy exists yet: no routing rules have been published, so a workflow cannot be generated."];

        // The same approval and effectiveness test the planner applies before it matches facts.
        var inEffect = policies.Where(p => p.ApprovedByActorId != Guid.Empty
            && !string.IsNullOrWhiteSpace(p.SourceReference) && p.EffectiveFrom <= now
            && (!p.EffectiveUntil.HasValue || p.EffectiveUntil > now)).ToList();
        if (inEffect.Count == 0)
            return [$"No approved routing policy is in effect: {policies.Count} routing policy version(s) exist, "
                + "but none is both approved with a source reference and currently effective."];

        // (b) an approved policy exists, but the verified facts it needs are missing or blank
        var messages = new List<string>();
        foreach (var policy in inEffect.OrderBy(p => p.Identifier, StringComparer.Ordinal).ThenBy(p => p.Version, StringComparer.Ordinal))
        {
            var label = $"Routing policy {policy.Identifier} {policy.Version}";
            if (policy.ApplicableFacts.Count == 0)
            {
                messages.Add($"{label} has no applicability conditions, so it cannot be selected.");
                continue;
            }

            var keys = policy.ApplicableFacts.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            var missing = keys.Where(k => !facts.TryGetValue(k, out var value) || string.IsNullOrWhiteSpace(value)).ToList();
            if (missing.Count > 0)
                messages.Add($"{label} cannot be applied because these verified facts are missing or blank: {string.Join(", ", missing)}. "
                    + "Verify them before generating a workflow.");

            // (c) the facts are present but this policy has no rule for their verified values
            var unmatched = keys.Except(missing).Where(k => !RoutingPolicyApplicability.Matches(
                policy with { ApplicableFacts = new Dictionary<string, string> { [k] = policy.ApplicableFacts[k] } }, facts)).ToList();
            if (unmatched.Count > 0)
                messages.Add($"{label} has no rule for the verified value of: {string.Join(", ", unmatched)}.");
        }

        // Never drop a blocker silently: if nothing above explains it, keep the original wording.
        return messages.Count > 0 ? messages : [Generic];
    }
}
