using System;
using System.Collections.Generic;
using StateLandGovernance.GovernanceIntelligence.Domain.Enums;
using StateLandGovernance.GovernanceIntelligence.Domain.ValueObjects;

namespace StateLandGovernance.GovernanceIntelligence.Domain.Entities;

/// <summary>
/// Concrete regulatory rule asserting minimum lease financial values.
/// </summary>
public sealed class MinimumLeaseValueRule : RegulatoryRule
{
    private const decimal AbsoluteMinimumAmount = 0.01m;
    private const decimal ValuationReviewThreshold = 1000.00m;

    public MinimumLeaseValueRule() : base(
        code: "RULE_MIN_LEASE_VALUE",
        name: "Minimum Lease Value Rule",
        description: "Research-configured sanity check on the proposed lease amount. The official annual rent in Regulation 21(2) lease notices is 2% (valuation under Rs. 5,000,000) or 4% (above) of the Chief Valuer's market value; this rule does not recompute that figure.",
        category: RuleCategory.Financial,
        isActive: true)
    {
    }

    public override void Evaluate(LeaseEvaluationInput input, List<Violation> violations, List<ComplianceCondition> conditions)
    {
        Evaluate(input, violations, conditions, DateTime.UtcNow);
    }

    public override void Evaluate(LeaseEvaluationInput input, List<Violation> violations, List<ComplianceCondition> conditions, DateTime evaluationTimestamp)
    {
        if (input.LeaseAmount < AbsoluteMinimumAmount)
        {
            violations.Add(new Violation(Code, $"Lease amount of {input.LeaseAmount:C} is invalid; it must be greater than zero."));
        }
        else if (input.LeaseAmount < ValuationReviewThreshold)
        {
            conditions.Add(new ComplianceCondition(
                $"Proposed lease fee of {input.LeaseAmount:C} is below the research-configured review threshold of {ValuationReviewThreshold:C}. Confirm it against the Chief Valuer's valuation (annual rent is normally 2% or 4% of market value).",
                evaluationTimestamp.AddDays(45)));
        }
    }
}
