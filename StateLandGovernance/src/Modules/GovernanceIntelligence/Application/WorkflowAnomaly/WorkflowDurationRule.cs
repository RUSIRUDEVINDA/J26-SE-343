namespace StateLandGovernance.GovernanceIntelligence.Application.WorkflowAnomaly;

/// <summary>
/// Outcome of the whole-case duration rule. Advisory only: a duration outside the expected range is a signal for a
/// human reviewer, not a finding of misconduct or a decision.
/// </summary>
public enum WorkflowDurationOutcome
{
    WithinRange,
    OverLimit,
    UnderMinimum
}

/// <summary>
/// Transparent, deterministic duration check shown next to (never inside) the frozen model verdict.
/// </summary>
public sealed record WorkflowDurationRuleResult(
    string RuleVersion,
    string Outcome,
    bool Triggered,
    double ElapsedDays,
    double MinimumDays,
    double MaximumDays,
    string Explanation);

/// <summary>
/// Whole-case duration rule confirmed by the study owner's officers and supervisor: a completed case that takes more
/// than 60 days, or fewer than 14 days, from its first to its last event is unusual and recommended for review.
/// Both limits are strict: exactly 14 or exactly 60 days is within range. The frozen model's Flagged value is not
/// affected; this rule is evaluated separately from <see cref="WorkflowAnomalyAssessment.ElapsedDays"/>.
/// </summary>
public static class WorkflowDurationRule
{
    public const string Version = "workflow_duration_rule_v1";
    public const double MinimumDays = 14.0;
    public const double MaximumDays = 60.0;

    public static WorkflowDurationRuleResult Evaluate(double elapsedDays)
    {
        if (!double.IsFinite(elapsedDays) || elapsedDays < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsedDays), "ElapsedDays must be a finite non-negative number.");
        }

        if (elapsedDays > MaximumDays)
        {
            return Build(WorkflowDurationOutcome.OverLimit, elapsedDays,
                $"The completed case took {elapsedDays:0.#} days, which is more than the {MaximumDays:0} day limit. " +
                "This is an advisory signal for a reviewer, not a finding of misconduct.");
        }

        if (elapsedDays < MinimumDays)
        {
            return Build(WorkflowDurationOutcome.UnderMinimum, elapsedDays,
                $"The completed case took {elapsedDays:0.#} days, which is less than the {MinimumDays:0} day minimum. " +
                "This is an advisory signal for a reviewer, not a finding of misconduct.");
        }

        return Build(WorkflowDurationOutcome.WithinRange, elapsedDays,
            $"The completed case took {elapsedDays:0.#} days, within the expected {MinimumDays:0} to {MaximumDays:0} day range.");
    }

    private static WorkflowDurationRuleResult Build(WorkflowDurationOutcome outcome, double elapsedDays, string explanation) =>
        new(Version, outcome.ToString(), outcome != WorkflowDurationOutcome.WithinRange, elapsedDays, MinimumDays, MaximumDays, explanation);
}
