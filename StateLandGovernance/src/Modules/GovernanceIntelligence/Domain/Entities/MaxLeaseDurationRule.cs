using System;
using System.Collections.Generic;
using StateLandGovernance.GovernanceIntelligence.Domain.Enums;
using StateLandGovernance.GovernanceIntelligence.Domain.ValueObjects;

namespace StateLandGovernance.GovernanceIntelligence.Domain.Entities;

/// <summary>
/// Lease-term rule.
/// Sources (reviewed December 2026; confirm with the Land Commissioner General's Department before relying on it):
/// - Standard term: State Land Regulation 21(2) lease notices in the Gazette (Part III, Land Commissioner General's
///   Department) state a term of thirty (30) years.
/// - 99-year ceiling: the Land (Restrictions on Alienation) Act, section 5(1) proviso, caps leases to foreigners and
///   foreign-majority companies at 99 years. The State Lands Ordinance text reviewed sets no general maximum term.
/// - Terms above 30 years (for example 35, 50 or 99 years) appear in Cabinet-approved investment leases, not in the
///   standard Regulation 21(2) lease.
/// </summary>
public sealed class MaxLeaseDurationRule : RegulatoryRule
{
    private const int LegalLimitYears = 99;
    private const int ConditionalThresholdYears = 30;

    public MaxLeaseDurationRule() : base(
        code: "RULE_LEASE_MAX_DURATION",
        name: "Maximum Lease Duration Rule",
        description: "Flags lease terms above the 99-year ceiling that applies to foreign lessees (Land (Restrictions on Alienation) Act s.5(1)) and terms above the standard 30-year Regulation 21(2) lease, which need a confirmed approval route.",
        category: RuleCategory.LeaseTerm,
        isActive: true)
    {
    }

    public override void Evaluate(LeaseEvaluationInput input, List<Violation> violations, List<ComplianceCondition> conditions)
    {
        Evaluate(input, violations, conditions, DateTime.UtcNow);
    }

    public override void Evaluate(LeaseEvaluationInput input, List<Violation> violations, List<ComplianceCondition> conditions, DateTime evaluationTimestamp)
    {
        if (input.LeaseDurationYears <= 0)
        {
            violations.Add(new Violation(Code, "Lease duration must be greater than zero."));
            return;
        }

        if (input.LeaseDurationYears > LegalLimitYears)
        {
            violations.Add(new Violation(Code, $"Lease duration of {input.LeaseDurationYears} years exceeds the {LegalLimitYears}-year maximum set by the Land (Restrictions on Alienation) Act for leases to foreign lessees. Officer to confirm lessee status and approval route."));
        }
        else if (input.LeaseDurationYears > ConditionalThresholdYears)
        {
            conditions.Add(new ComplianceCondition(
                $"Lease duration of {input.LeaseDurationYears} years is longer than the standard 30-year State Land Regulation 21(2) lease and requires explicit ministerial review; confirm the approval route (Minister or Cabinet) with the Land Commissioner General's Department.",
                evaluationTimestamp.AddDays(90)));
        }
    }
}
