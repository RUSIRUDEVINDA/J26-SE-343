import type { CaseScreeningState, ScreeningDecision } from "../types/caseScreening";

/** The server accepts a reason of 10 to 500 characters (CaseScreeningService.AcknowledgeExtentAsync). */
export const ACK_REASON_MIN = 10;
export const ACK_REASON_MAX = 500;

export function acknowledgementReasonProblem(reason: string): string | null {
  const text = reason.trim();
  if (text.length < ACK_REASON_MIN) return `Write at least ${ACK_REASON_MIN} characters explaining why the extent difference is acceptable.`;
  if (text.length > ACK_REASON_MAX) return `Keep the reason under ${ACK_REASON_MAX} characters.`;
  return null;
}

export type DecisionView = { kind: ScreeningDecision["kind"]; title: string; tone: "success" | "warning" | "danger";
  who: string; reason: string; missing: string[]; conditions: string[]; confirmedOutsideScreening: string[]; notAssessed: string[] };

/** What the officer is told, for each decision C3 can make. The text is C3's own; reasons come straight from the server. */
export function decisionView(decision: ScreeningDecision | null | undefined): DecisionView | null {
  if (!decision) return null;
  const common = { reason: decision.reason, missing: decision.missingRuleInputs ?? [], conditions: decision.conditions ?? [], confirmedOutsideScreening: decision.confirmedOutsideScreening ?? [], notAssessed: decision.notAssessed ?? [], kind: decision.kind };
  switch (decision.kind) {
    case "Cleared": return { ...common, title: "Cleared: the workflow can continue", tone: "success", who: "No further screening action is needed." };
    case "NeedsMoreInformation": return { ...common, title: "More information is needed", tone: "warning",
      who: "Back to the officer or the system. The Commissioner is not asked until the inputs below are supplied." };
    case "CommissionerReview": return { ...common, title: "Referred to the Land Commissioner", tone: "danger",
      who: "The case stops for the Commissioner's review when the workflow starts. Conditions are recorded as notes and are not applied." };
    default: return null;
  }
}

export const usesNonDefaultApplicability = (state: CaseScreeningState | null | undefined): boolean =>
  Boolean(state?.applicabilityProfile) && state!.applicabilityProfile!.toLowerCase() !== "default";

export type AcknowledgementStatus = "none" | "needed" | "acknowledged" | "stale";
/** Read from the server's own notes and missing-input lines, so the web never decides on its own whether a difference is acknowledged. */
export function acknowledgementStatus(state: CaseScreeningState | null | undefined): AcknowledgementStatus {
  if (!state) return "none";
  const notes = state.notes ?? [];
  if (notes.some((n) => /no longer applies/i.test(n))) return "stale";
  if (state.missingInputs.some((m) => /must acknowledge/i.test(m))) return "needed";
  if (notes.some((n) => /Acknowledged by officer/i.test(n))) return "acknowledged";
  return "none";
}
