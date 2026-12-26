namespace StateLandGovernance.LeaseFeasibility.Application.Proposals;

public sealed record ProposalField(string Key, string Label);
public sealed record ProposalRequirement(int Number, string Title, string SinhalaTitle, int SourcePage, IReadOnlyList<ProposalField> Fields);
public sealed record ProposalReference(string Id, string Document, string Role, string ProjectType, int PdfPage, int SectionNumber, string Summary)
{
    public IReadOnlyList<int> PdfPages { get; init; } = new[] { PdfPage };
}
public sealed record ProposalGenerationRequest(string ApplicationId, string ProjectName, string Purpose,
    Dictionary<string, string> Facts, ProposalBudget? Budget = null, bool UseAi = false, string Language = "en", ReviewedProposalFinancialInput? ReviewedFinancials = null);
public sealed record ReviewedProposalFinancialInput(decimal? Income, decimal? Balance, decimal? Debt,
    decimal? Lease, decimal? Consistency, int? Overdrafts, string? Grade, bool? DefaultHistory, bool Confirmed,
    IReadOnlyList<ProposalEvidenceDocument>? Documents = null, IReadOnlyDictionary<string, string>? FieldSources = null, bool IncludeCrib = true);
public sealed record ProposalEvidenceDocument(string FileName, string Kind, int PagesRead, int TotalPages, bool IsComplete);
// Projected operating values are applicant estimates, not personal income or approved lease terms.
public sealed record ProposalBudget(decimal? InitialInvestment, decimal? OwnFunding,
    decimal? MonthlySales, decimal? MonthlyProductionCosts, decimal? MonthlyOperatingCosts,
    decimal? MonthlyLeasePayment = null);
public sealed record ProposalConsistencyFinding(string Code, string Severity, string Message);
public sealed record ProposalReviewedSnapshot(decimal MonthlyIncome, decimal AverageBankBalance, decimal MonthlyDebt,
    decimal AssessedLeasePayment, string? OriginalCribGrade, string Grade, decimal Score, string Action,
    decimal AvailableMonthlyLeasePayment, bool IsWithinCapacity, string CapacityRule,
    IReadOnlyList<ProposalEvidenceDocument> Documents, IReadOnlyDictionary<string, string> FieldSources);
public sealed record ProposalConsistencyReview(string Status, ProposalReviewedSnapshot? Snapshot,
    decimal? MonthlySurplusAfterLease, IReadOnlyList<ProposalConsistencyFinding> Findings);
public sealed record ProposalFinancialSummary(decimal? FundingGap, decimal? MonthlyGrossProfit,
    decimal? MonthlyNetProfit, decimal? AnnualSales, decimal? AnnualProductionCosts,
    decimal? AnnualOperatingCosts, decimal? AnnualNetProfit);
public sealed record ProposalSection(int Number, string Title, string Content,
    IReadOnlyList<string> MissingFields, IReadOnlyList<ProposalReference> References, string? SuggestedNarrative = null);
public sealed record ProposalDraft(string ProposalId, string ApplicationId, string ProjectName,
    string TemplateVersion, string GenerationMode, DateTimeOffset GeneratedAt,
    IReadOnlyList<ProposalSection> Sections, ProposalFinancialSummary Financials,
    IReadOnlyList<string> Warnings, string Text)
{
    public ProposalConsistencyReview? ConsistencyReview { get; init; }
}
public interface IProposalReferenceRetriever
{
    IReadOnlyList<ProposalReference> Retrieve(int sectionNumber, string purpose);
}
public interface IProposalNarrativeGenerator
{
    bool IsConfigured { get; }
    Task<IReadOnlyDictionary<int, string>> GenerateAsync(ProposalGenerationRequest request,
        IReadOnlyList<ProposalSection> sections, CancellationToken cancellationToken);
}
