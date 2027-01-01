// Institutions the reviewed routing rules SUGGEST for a case. A suggestion is never part of the plan; the DS decides, and
// adding one goes through the existing governed department action (POST .../workflow-execution/departments).

export type PlanSuggestion = { institution: string; ruleIds: string[]; reason: string };
export type DismissedSuggestion = { institution: string; at: string };
export type SuggestionStorage = Pick<Storage, "getItem" | "setItem">;

const REASON_LIMIT = 480;

/** The reason sent with the existing add-department action, so the revision history shows where the idea came from. */
export function suggestionReason(suggestion: PlanSuggestion): string {
  const text = `Suggested by rule ${suggestion.ruleIds.join(", ")}: ${suggestion.reason}`;
  return text.length <= REASON_LIMIT ? text : `${text.slice(0, REASON_LIMIT - 1).trimEnd()}…`;
}

/** The exact body the existing action expects (AddDepartmentRequest). No new endpoint is involved. */
export function addDepartmentBody(suggestion: PlanSuggestion, expectedExecutionRevision: number, expectedCaseRevision: number) {
  return { expectedExecutionRevision, expectedCaseRevision, institution: suggestion.institution, reason: suggestionReason(suggestion) };
}

/** Before approval the DS adds an institution to the draft plan (a governed revision). After the workflow starts, use the execution action instead. */
export type PlanAdditionAvailability = { allowed: boolean; message: string };
export const PLAN_ADDITION_REASON_LIMIT = 400;
export const addInstitutionPath = (caseId: string) => `/api/workflow-governance/cases/${encodeURIComponent(caseId)}/workflow-plan/add-institution`;

/** The reason recorded on the plan revision for a suggestion: names the rule, within the server's 400-character limit. */
export function planAdditionReason(suggestion: PlanSuggestion): string {
  const text = `Suggested by rule ${suggestion.ruleIds.join(", ")}: ${suggestion.reason}`;
  return text.length <= PLAN_ADDITION_REASON_LIMIT ? text : `${text.slice(0, PLAN_ADDITION_REASON_LIMIT - 1).trimEnd()}…`;
}

/** The exact body POST .../workflow-plan/add-institution expects. The displayed revisions are sent so a stale screen is rejected. */
export function addInstitutionBody(
  state: { snapshotId?: string; caseRevision: number; activePlan?: { id: string; revision: number } },
  institution: string, reason: string, ruleIds: string[] = [],
) {
  return {
    verifiedFactSnapshotId: state.snapshotId, expectedCaseRevision: state.caseRevision,
    expectedPlanId: state.activePlan?.id, expectedPlanRevision: state.activePlan?.revision,
    institution, reason: reason.trim(), ruleIds,
  };
}

/** Shown to the DS in the execution workspace: which adding action applies now, and when it stops being possible. */
export const EXECUTION_ADDITION_MESSAGE =
  "The workflow has started, so an institution is added here as a governed revision. This is possible only after the DS decision and before the Survey or provincial stage starts. Before the plan was approved, institutions were added from the plan page instead.";

export const canSubmitAddition = (institution: string, reason: string) => institution.trim().length > 0 && reason.trim().length > 0;

/** A stage the DS added carries "Added by DS: <reason>" (or "Added by rule X: ..." when a rule added it). */
export function additionLabel(explanation: string): string | null {
  const prefix = "Added by DS:";
  return explanation.startsWith(prefix) && explanation.slice(prefix.length).trim() ? `${prefix} ${explanation.slice(prefix.length).trim()}` : null;
}

export const suggestionsPath = (caseId: string) => `/api/workflow-governance/cases/${encodeURIComponent(caseId)}/workflow-execution/suggestions`;
export const dismissedStorageKey = (caseId: string) => `wg.suggestions.dismissed.${caseId}`;

export function readDismissed(storage: SuggestionStorage | undefined, caseId: string): DismissedSuggestion[] {
  try {
    const parsed = JSON.parse(storage?.getItem(dismissedStorageKey(caseId)) ?? "[]");
    return Array.isArray(parsed) ? parsed.filter((x): x is DismissedSuggestion => typeof x?.institution === "string" && typeof x?.at === "string") : [];
  } catch { return []; }
}

export function dismissSuggestion(list: DismissedSuggestion[], institution: string, now: Date): DismissedSuggestion[] {
  return list.some(x => x.institution === institution) ? list : [...list, { institution, at: now.toISOString() }];
}

export function writeDismissed(storage: SuggestionStorage | undefined, caseId: string, list: DismissedSuggestion[]) {
  try { storage?.setItem(dismissedStorageKey(caseId), JSON.stringify(list)); } catch { /* storage unavailable: the hide just does not persist */ }
}

export function visibleSuggestions(all: PlanSuggestion[] | undefined, dismissed: DismissedSuggestion[]): PlanSuggestion[] {
  const hidden = new Set(dismissed.map(x => x.institution));
  return (all ?? []).filter(s => !hidden.has(s.institution));
}

const NAMES: Record<string, string> = {
  COAST_CONSERVATION_DEPARTMENT: "Coast Conservation Department", DEPARTMENT_OF_ARCHAEOLOGY: "Department of Archaeology",
  URBAN_DEVELOPMENT_AUTHORITY: "Urban Development Authority", NATIONAL_HOUSING_DEVELOPMENT_AUTHORITY: "National Housing Development Authority",
  BOARD_OF_INVESTMENT: "Board of Investment", IRRIGATION_DEPARTMENT: "Irrigation Department", FOREST_DEPARTMENT: "Department of Forest Conservation",
  WILDLIFE_CONSERVATION_DEPARTMENT: "Department of Wildlife Conservation", MAHAWELI_AUTHORITY: "Mahaweli Authority",
  ROAD_DEVELOPMENT_AUTHORITY: "Road Development Authority", SRI_LANKA_RAILWAYS: "Sri Lanka Railways",
  NATIONAL_BUILDING_RESEARCH_ORGANISATION: "National Building Research Organisation", CENTRAL_ENVIRONMENTAL_AUTHORITY: "Central Environmental Authority",
};
export const institutionLabel = (code: string) =>
  NAMES[code] ?? code.split("_").map(part => part.charAt(0) + part.slice(1).toLowerCase()).join(" ");
