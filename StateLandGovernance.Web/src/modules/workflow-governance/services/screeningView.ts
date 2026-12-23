import type { CaseScreeningState } from "../types/caseScreening";

/**
 * What C3 may honestly say about a case's governance screening. It reads C3's own CaseScreeningState
 * (GET /screening) and never invents a result. Only a current, cleared assessment lets the case continue.
 */
export type ScreeningViewKind =
  | "notRun"          // inputs are present, nothing has been evaluated yet
  | "pending"         // a run was requested but no result is stored
  | "blockedMissing"  // required inputs are missing, so screening cannot run
  | "stale"           // a result exists but the inputs changed since
  | "cleared"
  | "advisory"        // requires review, or recommended with conditions
  | "blockedFindings" // C4 returned a blocking result
  | "insufficient";   // C4 says it had too little information

export type ScreeningView = {
  kind: ScreeningViewKind;
  title: string;
  summary: string;
  tone: "success" | "warning" | "danger" | "neutral";
  /** True only for a current, cleared assessment. */
  canContinue: boolean;
  overallStatus?: string;
};

type Assessment = NonNullable<CaseScreeningState["latestAssessment"]>["assessment"];

function hasBlockingFinding(assessment: Assessment): boolean {
  return (assessment.consolidatedFindings ?? []).some((finding) => finding.isBlocking === true);
}

export function screeningView(state: CaseScreeningState | null | undefined): ScreeningView | null {
  if (!state) return null;
  if (state.status === "BlockedIncomplete" || (state.missingInputs?.length ?? 0) > 0) {
    return { kind: "blockedMissing", title: "Screening cannot run yet", tone: "danger", canContinue: false,
      summary: "Some inputs are missing. Screening has not been run, and no result has been recorded." };
  }
  if (state.status === "Pending") {
    return { kind: "pending", title: "Screening requested", tone: "neutral", canContinue: false,
      summary: "A screening run was requested but no result is stored yet." };
  }
  if (state.status === "ReadyForScreening" || !state.latestAssessment) {
    return { kind: "notRun", title: "Screening not run", tone: "neutral", canContinue: false,
      summary: "All required inputs are present. Run screening to get a result." };
  }
  const assessment = state.latestAssessment.assessment;
  const overall = assessment.overallStatus;
  if (state.status === "Stale" || !state.isCurrent) {
    return { kind: "stale", title: "Screening result is out of date", tone: "warning", canContinue: false, overallStatus: overall,
      summary: "The case changed after this result was produced. Run screening again before continuing." };
  }
  if (hasBlockingFinding(assessment) || overall === "Blocked") {
    return { kind: "blockedFindings", title: "Screening blocked this application", tone: "danger", canContinue: false, overallStatus: overall,
      summary: "A blocking finding was recorded. The application cannot continue to the workflow." };
  }
  if (overall === "Cleared") {
    return { kind: "cleared", title: "Screening cleared", tone: "success", canContinue: true, overallStatus: overall,
      summary: "No blocking findings. This application may continue to workflow generation." };
  }
  if (overall === "RequiresReview" || overall === "RecommendedWithConditions") {
    return { kind: "advisory", title: "Needs review before continuing", tone: "warning", canContinue: false, overallStatus: overall,
      summary: "Screening found points that need a manual review. The application cannot continue until that review is done." };
  }
  if (overall === "InsufficientInformation") {
    return { kind: "insufficient", title: "More information is needed", tone: "warning", canContinue: false, overallStatus: overall,
      summary: "C4 did not have enough information to decide. Supply the missing information and run screening again." };
  }
  return { kind: "blockedFindings", title: "Screening did not clear this application", tone: "danger", canContinue: false, overallStatus: overall,
    summary: "The result is not a clear pass, so the application cannot continue." };
}

export function screeningCanContinue(state: CaseScreeningState | null | undefined): boolean {
  return screeningView(state)?.canContinue === true;
}

/** Short text for the step list. It never claims a pass unless C3 has a current cleared result. */
export function screeningStepSummary(state: CaseScreeningState | null | undefined, demoContinue: boolean): string {
  if (screeningCanContinue(state)) return "Screening cleared";
  if (demoContinue) return "Skipped (demo only)";
  const view = screeningView(state);
  if (!view) return "Review screening results";
  switch (view.kind) {
    case "blockedMissing": return "Inputs missing";
    case "notRun": return "Not run";
    case "stale": return "Run again";
    case "advisory": return "Needs review";
    case "blockedFindings": return "Blocked";
    case "insufficient": return "More information needed";
    default: return "In progress";
  }
}

/** The local-demo bypass is offered only when the development opt-in flag is on. It never changes the server. */
export function isDemoScreeningBypassEnabled(
  // The literal process.env.NEXT_PUBLIC_* expression is what Next.js replaces in the browser bundle,
  // so it must stay spelled out here and not be read through an alias of process.env.
  flag: string | undefined = process.env.NEXT_PUBLIC_WORKFLOW_GOVERNANCE_DEV_AUTH,
): boolean {
  return flag === "true";
}

export type ScreeningRunDeps = {
  run: (state: CaseScreeningState) => Promise<CaseScreeningState>;
  get: (caseId: string, snapshotId?: string, parcelId?: string) => Promise<CaseScreeningState>;
};

export type ScreeningRunOutcome = {
  state: CaseScreeningState;
  /** A line for the officer when the run did not produce a new result. */
  notice: string | null;
};

/**
 * Runs screening. The server answers 409 when inputs are missing, and the API client drops the structured list
 * from that body, so on a 409 the state is read again with GET (which returns the same structured list).
 * Any other failure is rethrown so the page can show it.
 */
export async function runScreeningWithBlockFallback(state: CaseScreeningState, deps: ScreeningRunDeps): Promise<ScreeningRunOutcome> {
  try {
    return { state: await deps.run(state), notice: null };
  } catch (error) {
    if ((error as { status?: number } | null)?.status !== 409) throw error;
    const fresh = await deps.get(state.caseId, state.verifiedFactSnapshotId, state.parcelId);
    return {
      state: fresh,
      notice: fresh.status === "BlockedIncomplete"
        ? "Screening was not run because some inputs are missing. They are listed below."
        : "The case changed while you were working, so screening was not run. Check the result below and run it again.",
    };
  }
}
