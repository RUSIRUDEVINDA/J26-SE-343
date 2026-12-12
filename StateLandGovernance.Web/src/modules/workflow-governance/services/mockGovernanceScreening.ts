// PP1 mock governance screening result. This is isolated frontend demonstration data.
// It does not call, represent, or depend on a live Component 4 service.
export const pp1MockGovernanceScreening = {
  results: [
    { id: "early-governance", label: "Early governance screening", status: "Passed", verification: "Verified" },
    { id: "regulatory", label: "Regulatory screening", status: "Passed", verification: "Verified" },
    { id: "conflict", label: "Conflict screening", status: "Passed", verification: "Verified" },
  ],
  overallResult: "No issues identified",
} as const;

export function screeningStorageKey(caseId: string): string {
  return `c3:pp1-governance-screening:${caseId}`;
}
