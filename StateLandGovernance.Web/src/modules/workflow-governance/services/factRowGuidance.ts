/**
 * One short line and one matching action for a row of the Verify list.
 *
 * The reason and next step are computed once on the server (FieldRowGuidance) from the row
 * status and the analysis run. This helper only turns that server reason code into the button
 * the page should offer. It never reads, builds or suggests a field value.
 */
export type FactRowAction = "rerun" | "wait" | "recordFromPdf" | "compareWithPdf" | "verify" | "none";

export type FactRowGuidanceInput = {
  reasonCode?: string | null;
  reasonText?: string | null;
  nextAction?: string | null;
};

const actionByReasonCode: Record<string, FactRowAction> = {
  ANALYSIS_FAILED: "rerun",
  ANALYSIS_NOT_AVAILABLE: "rerun",
  ANALYSIS_IN_PROGRESS: "wait",
  NO_VALUE_FOUND: "recordFromPdf",
  QUOTE_NOT_MATCHED: "compareWithPdf",
  MACHINE_VALUE_GROUNDED: "verify",
};

export function factRowGuidance(row: FactRowGuidanceInput): { line: string | null; action: FactRowAction } {
  const reason = row.reasonText?.trim();
  if (!reason) return { line: null, action: "none" };
  const next = row.nextAction?.trim();
  const code = row.reasonCode ?? "";
  return {
    line: next ? `${reason} ${next}` : reason,
    // Own properties only, so a name such as "constructor" can never select an action.
    action: Object.prototype.hasOwnProperty.call(actionByReasonCode, code) ? actionByReasonCode[code] : "none",
  };
}
