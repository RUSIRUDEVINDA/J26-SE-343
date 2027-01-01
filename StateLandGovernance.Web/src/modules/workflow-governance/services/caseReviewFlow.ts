export const caseReviewSteps = [
  { id: "facts", label: "Verify extracted facts" },
  { id: "completeness", label: "Completeness review" },
  { id: "corrections", label: "Corrections" },
  { id: "screening", label: "Governance screening" },
  { id: "planning", label: "Generated workflow" },
] as const;

export type CaseReviewStep = (typeof caseReviewSteps)[number]["id"];

export function isCaseReviewStep(value: string | null): value is CaseReviewStep {
  return caseReviewSteps.some((step) => step.id === value);
}

export function isActiveCaseReviewStep(active: CaseReviewStep, candidate: CaseReviewStep): boolean {
  return active === candidate;
}

export type CaseReviewProgress = {
  factsComplete: boolean;
  completenessComplete: boolean;
  correctionRequestsExist?: boolean;
  correctionsResolved: boolean;
  screeningPassed: boolean;
};

export type CaseReviewStepState = "completed" | "current" | "available" | "locked";

export function isScreeningAcknowledgementCurrent(acknowledged: boolean, progress: CaseReviewProgress): boolean {
  return acknowledged && progress.completenessComplete && progress.correctionsResolved;
}

export function canOpenCaseReviewStep(step: CaseReviewStep, progress: CaseReviewProgress): boolean {
  if (step === "facts") return true;
  if (step === "completeness") return progress.factsComplete || Boolean(progress.correctionRequestsExist);
  // Open early when an applicant has something to respond to. Otherwise show
  // the empty corrections history only after completeness review is finished.
  if (step === "corrections") return Boolean(progress.correctionRequestsExist || progress.completenessComplete);
  if (step === "screening") return progress.factsComplete && progress.completenessComplete && progress.correctionsResolved;
  return progress.factsComplete && progress.completenessComplete && progress.correctionsResolved && progress.screeningPassed;
}

export function caseReviewStepState(
  step: CaseReviewStep,
  active: CaseReviewStep,
  progress: CaseReviewProgress,
): CaseReviewStepState {
  if (step === active && canOpenCaseReviewStep(step, progress)) return "current";
  const completed = step === "facts" ? progress.factsComplete
    : step === "completeness" ? progress.completenessComplete
    : step === "corrections" ? progress.correctionsResolved
    : step === "screening" ? progress.screeningPassed
    : false;
  if (completed) return "completed";
  return canOpenCaseReviewStep(step, progress) ? "available" : "locked";
}

export function caseReviewStepSummary(step: CaseReviewStep, progress: CaseReviewProgress, factCount: number): string {
  if (step === "facts") return progress.factsComplete ? `${factCount}/${factCount} verified` : "Complete fact verification";
  if (step === "completeness") return progress.completenessComplete ? "Review complete" : "Complete the review";
  if (step === "corrections") return progress.correctionsResolved ? "All requests resolved" : "Resolve outstanding corrections";
  if (step === "screening") return progress.screeningPassed ? "Screening cleared" : "Review screening results";
  return progress.screeningPassed ? "Ready" : "Complete governance screening first";
}
