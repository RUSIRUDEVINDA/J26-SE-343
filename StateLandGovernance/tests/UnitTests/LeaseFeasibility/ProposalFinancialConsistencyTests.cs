using StateLandGovernance.LeaseFeasibility.Application.Commands;
using StateLandGovernance.LeaseFeasibility.Application.Proposals;

namespace StateLandGovernance.UnitTests.LeaseFeasibility;

public sealed class ProposalFinancialConsistencyTests
{
    private static ReviewedProposalFinancialInput Evidence(string grade = "A1") => new(
        200000, 162918.03m, 20000, 20000, 1, 0, grade, false, true,
        new[] { new ProposalEvidenceDocument("bank.pdf", "bank", 6, 6, true), new ProposalEvidenceDocument("crib.pdf", "crib", 10, 10, true) },
        new Dictionary<string, string> { ["income"] = "bank.pdf: salary credits, pages 1-6" });
    private static ProposalGenerationRequest Request() => new("TEST", "Nursery", "Cultivation", new(),
        new(2400000, 2400000, 500000, 180000, 120000, 20000), ReviewedFinancials: Evidence());
    private static ProposalConsistencyReview Review(ProposalGenerationRequest request) => GenerateLeaseProposalCommandHandler.Review(request);

    [Theory]
    [InlineData("A1")]
    [InlineData("a3")]
    [InlineData("A")]
    public void CarriesSubgradeAndRecalculatesInsteadOfGuessingScore(string grade)
    {
        var result = Review(Request() with { ReviewedFinancials = Evidence(grade) });
        Assert.Equal(100m, result.Snapshot!.Score);
        Assert.Equal("A", result.Snapshot.Grade);
        Assert.Equal(grade.ToUpperInvariant(), result.Snapshot.OriginalCribGrade);
        Assert.Equal(100000m, result.Snapshot.AvailableMonthlyLeasePayment);
        Assert.Equal(180000m, result.MonthlySurplusAfterLease);
        Assert.Equal(2, result.Snapshot.Documents.Count);
        Assert.Contains("pages 1-6", result.Snapshot.FieldSources["income"]);
    }
    [Fact]
    public void HistoricalBalanceCannotVerifyInvestmentFunds()
    {
        var result = Review(Request());
        Assert.Contains(result.Findings, f => f.Code == "OWN_FUNDING_ABOVE_HISTORICAL_BALANCE");
        Assert.Contains(result.Findings, f => f.Code == "OWN_FUNDING_NOT_VERIFIED");
        Assert.DoesNotContain(result.Findings, f => f.Code == "EXTERNAL_FUNDING_UNCONFIRMED");
        Assert.Equal("review-required", result.Status);
    }
    [Fact]
    public void DetectsFundingGapAndLossEvenWithStrongPersonalEvidence()
    {
        var result = Review(Request() with { Budget = new(2400000, 100000, 100000, 180000, 120000, 20000) });
        Assert.Equal("A", result.Snapshot!.Grade);
        Assert.Equal(-220000m, result.MonthlySurplusAfterLease);
        Assert.Equal("conflicts-found", result.Status);
        Assert.Contains(result.Findings, f => f.Code == "PROJECT_NO_OPERATING_SURPLUS");
        Assert.Contains(result.Findings, f => f.Code == "EXTERNAL_FUNDING_UNCONFIRMED" && f.Message.Contains("2,300,000"));
    }
    [Fact]
    public void FlagsLeaseMismatchAndCannotUseProjectedSalesToRaisePersonalCapacity()
    {
        var result = Review(Request() with { Budget = new(0, 0, 900000000, 10000, 10000, 120000) });
        Assert.Equal(100000m, result.Snapshot!.AvailableMonthlyLeasePayment);
        Assert.Contains(result.Findings, f => f.Code == "LEASE_PAYMENT_MISMATCH");
        Assert.Contains(result.Findings, f => f.Code == "PROPOSED_LEASE_CAPACITY_EXCEEDED");
    }
    [Fact]
    public void DetectsProjectUnableToCoverLeaseDespitePositivePreLeaseSurplus()
    {
        var result = Review(Request() with { Budget = new(0, 0, 100000, 60000, 30000, 20000) });
        Assert.Equal(-10000m, result.MonthlySurplusAfterLease);
        Assert.Contains(result.Findings, f => f.Code == "PROJECT_CANNOT_COVER_LEASE");
    }
    [Fact]
    public void FlagsLowPersonalCapacityDespiteProfitableProject()
    {
        var result = Review(Request() with { ReviewedFinancials = Evidence("E1") with { Income = 80000, Debt = 40000, Balance = 29393.44m, DefaultHistory = true } });
        Assert.Equal("E", result.Snapshot!.Grade);
        Assert.Equal("Reject", result.Snapshot.Action);
        Assert.Equal(8000m, result.Snapshot.AvailableMonthlyLeasePayment);
        Assert.Contains(result.Findings, f => f.Code == "PERSONAL_LEASE_CAPACITY_EXCEEDED");
    }
    [Fact]
    public void MissingFinancialEvidenceDoesNotBecomeZeroOrInventedAssessment()
    {
        var result = Review(Request() with { ReviewedFinancials = null, Budget = null });
        Assert.Null(result.Snapshot);
        Assert.Null(result.MonthlySurplusAfterLease);
        Assert.Equal("financial-evidence-missing", result.Status);
        Assert.Contains(result.Findings, f => f.Code == "PROJECT_BUDGET_INCOMPLETE");
    }
    [Fact]
    public void ExportBudgetSubtractsLeaseOnceAndDoesNotAssumeUnknownLeaseIsFree()
    {
        var result = GenerateLeaseProposalCommandHandler.Calculate(new(0, 0, 500000, 180000, 120000, 20000));
        Assert.Equal(180000m, result.MonthlyNetProfit);
        Assert.Equal(1680000m, result.AnnualOperatingCosts);
        Assert.Equal(2160000m, result.AnnualNetProfit);
        Assert.Null(GenerateLeaseProposalCommandHandler.Calculate(new(0, 0, 500000, 180000, 120000)).MonthlyNetProfit);
    }
    [Theory]
    [InlineData("XX")]
    [InlineData("A4")]
    [InlineData("0")]
    public void RejectsUnsupportedCreditGrades(string grade) => Assert.Throws<ArgumentException>(() => Review(Request() with { ReviewedFinancials = Evidence(grade) }));
    [Fact]
    public void CribCanBeLeftOutAndIsReportedAsNotAssessed()
    {
        var bankOnly = Evidence().Documents!.Where(d => d.Kind == "bank").ToArray();
        var withoutCrib = Evidence() with { IncludeCrib = false, Grade = null, DefaultHistory = null, Documents = bankOnly };
        var result = Review(Request() with { ReviewedFinancials = withoutCrib });
        Assert.Null(result.Snapshot!.OriginalCribGrade);
        Assert.Equal(100m, result.Snapshot.Score);
        Assert.Contains(result.Findings, f => f.Code == "CREDIT_HISTORY_NOT_ASSESSED");
        Assert.Throws<ArgumentException>(() => Review(Request() with { ReviewedFinancials = withoutCrib with { Documents = Evidence().Documents } }));
        Assert.Throws<ArgumentException>(() => Review(Request() with { ReviewedFinancials = withoutCrib with { IncludeCrib = true } }));
    }
    [Fact]
    public void RejectsIncompleteDocumentCoverageAndUnconfirmedInputs()
    {
        Assert.Throws<ArgumentException>(() => Review(Request() with { ReviewedFinancials = Evidence() with { Documents = new[] { new ProposalEvidenceDocument("crib.pdf", "crib", 2, 10, false) } } }));
        Assert.Throws<ArgumentException>(() => Review(Request() with { ReviewedFinancials = Evidence() with { Confirmed = false } }));
        Assert.Throws<ArgumentException>(() => Review(Request() with { Budget = Request().Budget! with { MonthlyLeasePayment = -1 } }));
    }
}
