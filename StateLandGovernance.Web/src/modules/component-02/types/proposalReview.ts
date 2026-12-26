export type ProposalEvidenceDocument = { fileName: string; kind: string; pagesRead: number; totalPages: number; isComplete: boolean };
export type ReviewedProposalFinancials = {
  income: number; balance: number; debt: number; lease: number; consistency: number; overdrafts: number;
  grade: string; defaultHistory: boolean; confirmed: boolean;
  documents: ProposalEvidenceDocument[]; fieldSources: Record<string, string>;
};
export type ProposalConsistencyReview = {
  status: string;
  monthlySurplusAfterLease: number | null;
  snapshot: null | {
    monthlyIncome: number; averageBankBalance: number; monthlyDebt: number; assessedLeasePayment: number;
    originalCribGrade: string; grade: string; score: number; action: string;
    availableMonthlyLeasePayment: number; isWithinCapacity: boolean; capacityRule: string;
    documents: ProposalEvidenceDocument[]; fieldSources: Record<string, string>;
  };
  findings: { code: string; severity: "error" | "warning"; message: string }[];
};
