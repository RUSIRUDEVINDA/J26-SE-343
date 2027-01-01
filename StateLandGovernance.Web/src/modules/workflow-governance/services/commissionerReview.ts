export type CommissionerReferral = { id: string; referredAt: string; source: string; referredBy: string; stageId?: string | null;
  reasonCode?: string | null; reason: string; evidenceReferences: string[] };
export type CommissionerReview = { id: string; processReference: string; isOpen: boolean; startedAt: string; referrals: CommissionerReferral[];
  releasedAt?: string | null; releasedBy?: string | null; releaseReason?: string | null };

export const RELEASE_REASON_MAX = 2000;
export function releaseReasonProblem(reason: string): string | null {
  const text = reason.trim();
  if (!text) return "Write why the case is released.";
  if (text.length > RELEASE_REASON_MAX) return `Keep the reason under ${RELEASE_REASON_MAX} characters.`;
  return null;
}
export const releaseBody = (expectedExecutionRevision: number, reason: string) => ({ expectedExecutionRevision, reason: reason.trim() });
export const releasePath = (caseId: string) => `/api/workflow-governance/cases/${encodeURIComponent(caseId)}/workflow-execution/commissioner-review/release`;

/** Conditions are written on the referral as "condition:..." references. They are shown as notes and never applied. */
export const referralConditions = (referral: CommissionerReferral): string[] =>
  referral.evidenceReferences.filter((e) => e.startsWith("condition:")).map((e) => e.slice("condition:".length));
export const referralEvidence = (referral: CommissionerReferral): string[] => referral.evidenceReferences.filter((e) => !e.startsWith("condition:"));

/** The audit entries in time order: each referral, then the release. */
export function auditEntries(review: CommissionerReview): { at: string; text: string }[] {
  const entries = review.referrals.map((r) => ({ at: r.referredAt, text: `Referred by ${r.referredBy} (${r.source}${r.reasonCode ? `, ${r.reasonCode}` : ""})` }));
  if (review.releasedAt) entries.push({ at: review.releasedAt, text: `Released by ${review.releasedBy ?? "unknown"}: ${review.releaseReason ?? ""}`.trim() });
  return entries.sort((a, b) => a.at.localeCompare(b.at));
}
