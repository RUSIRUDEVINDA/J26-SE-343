using System.Globalization;
using StateLandGovernance.LeaseFeasibility.Domain.Enums;
using StateLandGovernance.LeaseFeasibility.Domain.Exceptions;
using StateLandGovernance.LeaseFeasibility.Domain.Services;
using StateLandGovernance.LeaseFeasibility.Domain.ValueObjects;

namespace StateLandGovernance.LeaseFeasibility.Application.Proposals;

// Advisory comparisons, never an approval classifier or proof of available capital.
public static class ProposalFinancialConsistency
{
    public static ProposalConsistencyReview Review(ProposalGenerationRequest input)
    {
        var findings = new List<ProposalConsistencyFinding>();
        void Add(string code, string severity, string message) => findings.Add(new(code, severity, message));
        string Money(decimal value) => "LKR " + value.ToString("N2", CultureInfo.InvariantCulture);
        var evidence = input.ReviewedFinancials;
        ProposalReviewedSnapshot? snapshot = null;
        if (evidence == null)
            Add("FINANCIAL_EVIDENCE_MISSING", "warning", "Complete OCR review, confirm the inputs and run the financial assessment before comparing this proposal with personal finances.");
        else
        {
            var originalGrade = evidence.Grade?.Trim().ToUpperInvariant() ?? "";
            var validGrade = originalGrade.Length is 1 or 2 && "ABCDE".Contains(originalGrade[0]) &&
                (originalGrade.Length == 1 || originalGrade[1] is >= '1' and <= '3');
            if (!evidence.Confirmed || evidence.Income == null || evidence.Balance == null || evidence.Debt == null ||
                evidence.Lease == null || evidence.Consistency == null || evidence.Overdrafts == null ||
                (evidence.IncludeCrib && (evidence.DefaultHistory == null || !validGrade)))
                throw new ArgumentException("Confirm every financial assessment input. Missing or XX credit evidence requires review.");
            if (new[] { evidence.Income, evidence.Balance, evidence.Debt, evidence.Lease }.Any(value => value > 1_000_000_000_000m))
                throw new ArgumentException("Financial amounts must not exceed LKR 1 trillion.");
            var documents = evidence.Documents ?? Array.Empty<ProposalEvidenceDocument>();
            if (documents.Count > 3 || documents.Any(d => d == null || string.IsNullOrWhiteSpace(d.FileName) || d.FileName.Length > 255 ||
                d.Kind is not ("bank" or "salary" or "crib") || !d.IsComplete || d.PagesRead != d.TotalPages || d.TotalPages is < 1 or > 200))
                throw new ArgumentException("Every referenced financial document must finish extraction before proposal generation.");
            if (!evidence.IncludeCrib && documents.Any(d => d.Kind == "crib"))
                throw new ArgumentException("Remove the CRIB report or include CRIB in the assessment.");
            var sources = evidence.FieldSources ?? new Dictionary<string, string>();
            var knownKeys = new[] { "income", "balance", "debt", "lease", "consistency", "overdrafts", "grade", "defaultHistory" };
            if (sources.Count > 8 || sources.Any(pair => !knownKeys.Contains(pair.Key) || pair.Value == null || pair.Value.Length > 2000))
                throw new ArgumentException("Financial field-source descriptions are invalid.");
            try
            {
                var result = new FinancialFeasibilityScoringEngine().EvaluateFeasibility(new FinancialFeasibilityScoringInput(
                    input.ApplicationId, "proposal-applicant", evidence.Income.Value, evidence.Consistency.Value,
                    evidence.Lease.Value, evidence.Debt.Value, evidence.Balance.Value, evidence.Overdrafts.Value,
                    evidence.IncludeCrib ? Enum.Parse<CreditRiskGrade>(originalGrade[..1]) : null,
                    evidence.IncludeCrib ? evidence.DefaultHistory : null), DateTimeOffset.UtcNow);
                var capacity = result.PaymentCapacity!;
                snapshot = new(evidence.Income.Value, evidence.Balance.Value, evidence.Debt.Value, evidence.Lease.Value,
                    evidence.IncludeCrib ? originalGrade : null, result.Grade.ToString(), result.ScoreBreakdown.TotalScore, result.Action.ToString(),
                    capacity.AvailableMonthlyLeasePaymentLkr, capacity.IsWithinLimit, capacity.RuleVersion, documents, sources);
                if (!evidence.IncludeCrib)
                    Add("CREDIT_HISTORY_NOT_ASSESSED", "warning", "CRIB was not included, so credit grade and default history were not assessed. The score uses the remaining criteria only.");
                if (!capacity.IsWithinLimit)
                    Add("PERSONAL_LEASE_CAPACITY_EXCEEDED", "error", $"Assessed lease payment {Money(evidence.Lease.Value)} exceeds the available monthly lease capacity {Money(capacity.AvailableMonthlyLeasePaymentLkr)} under the project's research 60% rule, not government policy.");
                if (result.Action is FeasibilityAction.Reject or FeasibilityAction.Escalate or FeasibilityAction.ManualReview)
                    Add("PERSONAL_ASSESSMENT_REVIEW", "warning", $"The recalculated personal assessment is {result.Grade} / {result.Action}; generating a proposal does not override it.");
                if (documents.Count == 0)
                    Add("DOCUMENT_LINKS_MISSING", "warning", "Financial inputs are user-confirmed, but no extracted document references accompanied them.");
            }
            catch (InvalidFinancialProfileException ex) { throw new ArgumentException(ex.Message); }
            catch (OverflowException) { throw new ArgumentException("Financial assessment inputs exceed the supported range."); }
        }
        var b = input.Budget;
        if (b == null || new[] { b.InitialInvestment, b.OwnFunding, b.MonthlySales, b.MonthlyProductionCosts, b.MonthlyOperatingCosts, b.MonthlyLeasePayment }.Any(value => value == null))
            Add("PROJECT_BUDGET_INCOMPLETE", "warning", "Complete startup investment, own funding, sales, production costs, operating costs and the project's monthly lease estimate. Unknown amounts are not zero.");
        if (b?.InitialInvestment is decimal investment && b.OwnFunding is decimal own)
        {
            if (own > investment) Add("OWN_FUNDING_EXCEEDS_INVESTMENT", "warning", "Planned own funding exceeds the stated startup investment. Reconcile the budget.");
            if (investment > own) Add("EXTERNAL_FUNDING_UNCONFIRMED", "warning", $"The project has a funding gap of {Money(investment - own)}. Provide evidence of how the remaining funds will be obtained; a funding-plan statement alone is not verified finance.");
            if (own > 0)
                Add("OWN_FUNDING_NOT_VERIFIED", "warning", "Planned own funding needs separate evidence of current available, uncommitted capital. Salary and historical average bank balance do not verify that contribution.");
            if (snapshot != null && own > snapshot.AverageBankBalance)
                Add("OWN_FUNDING_ABOVE_HISTORICAL_BALANCE", "warning", $"Planned own funding {Money(own)} exceeds historical average bank balance {Money(snapshot.AverageBankBalance)}. Explain and evidence other capital sources. This comparison alone does not prove insufficient funds.");
        }
        decimal? surplus = b?.MonthlySales - b?.MonthlyProductionCosts - b?.MonthlyOperatingCosts;
        decimal? afterLease = surplus - b?.MonthlyLeasePayment;
        if (surplus <= 0) Add("PROJECT_NO_OPERATING_SURPLUS", "error", "Estimated sales do not exceed production and operating costs, before the separately entered lease payment. Revise the business assumptions.");
        else if (afterLease < 0) Add("PROJECT_CANNOT_COVER_LEASE", "error", $"Projected monthly surplus after the lease is {Money(afterLease.Value)}. The project estimates do not cover the lease, before tax, interest, depreciation and startup effects.");
        else if (afterLease == 0) Add("PROJECT_NO_LEASE_BUFFER", "warning", "The projected surplus after lease is zero; there is no buffer for unexpected costs.");
        if (snapshot != null && b?.MonthlyLeasePayment is decimal proposed)
        {
            if (proposed != snapshot.AssessedLeasePayment)
                Add("LEASE_PAYMENT_MISMATCH", "warning", $"The proposal uses {Money(proposed)} monthly lease, while the confirmed assessment used {Money(snapshot.AssessedLeasePayment)}. Reconcile the amounts and reassess before relying on that grade.");
            if (proposed > snapshot.AvailableMonthlyLeasePayment)
                Add("PROPOSED_LEASE_CAPACITY_EXCEEDED", "error", "The proposal's lease estimate exceeds personal lease capacity under the research 60% rule. Projected sales are not added to verified personal income to bypass this limit.");
        }
        return new(findings.Any(f => f.Severity == "error") ? "conflicts-found" : snapshot == null ? "financial-evidence-missing" : findings.Count > 0 ? "review-required" : "no-conflicts-detected",
            snapshot, afterLease, findings);
    }
}
