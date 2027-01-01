export type SubmissionModalState = "processing" | "success" | "partial" | "error";

/** The intake endpoint only returns after its single synchronous submission request ends. */
export const submissionProcessingStage = {
  label: "Extracting and sending your proposal data",
  description: "We’re reading your proposal and preparing the details for your application.",
} as const;

/** Only a completed analysis response supports telling the applicant processing finished. */
export function submissionStateForAnalysis(status: string): "success" | "partial" {
  return status.trim().toLowerCase() === "completed" ? "success" : "partial";
}

export function applicantTrackingHref(reference: string): string {
  return `/workflow-governance/applicant/tracking/${encodeURIComponent(reference)}`;
}

export function beginSubmissionOnce(lock: { current: boolean }): boolean {
  if (lock.current) return false;
  lock.current = true;
  return true;
}

export function shouldCloseSubmissionModal(key: string, state: SubmissionModalState): boolean {
  return key === "Escape" && state === "error";
}

export function submissionFocusTarget(count: number, activeIndex: number, shiftKey: boolean): number | null {
  if (count <= 0) return null;
  if (activeIndex < 0 || activeIndex >= count) return shiftKey ? count - 1 : 0;
  if (shiftKey && activeIndex === 0) return count - 1;
  if (!shiftKey && activeIndex === count - 1) return 0;
  return null;
}
