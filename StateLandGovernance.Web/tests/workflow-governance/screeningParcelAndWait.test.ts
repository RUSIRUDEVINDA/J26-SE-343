import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { ScreeningResultPanel, type ScreeningResultPanelProps } from "../../src/modules/workflow-governance/components/ScreeningResultPanel";
import { parseParcelId } from "../../src/modules/workflow-governance/services/screeningParcel";
import { runScreeningWithBlockFallback } from "../../src/modules/workflow-governance/services/screeningView";
import type { CaseScreeningState } from "../../src/modules/workflow-governance/types/caseScreening";

const PARCEL = "a906a3e5-3813-fb60-62b1-352231c09bc0";
const base = (over: Partial<CaseScreeningState> = {}): CaseScreeningState => ({
  caseId: "case-1", caseRevision: 3, verifiedFactSnapshotId: "snap-1", status: "ReadyForScreening", isCurrent: false, missingInputs: [], ...over,
});
const assessed = (): CaseScreeningState => base({
  status: "Assessed", isCurrent: true, parcelId: PARCEL,
  latestAssessment: { caseId: "case-1", snapshotId: "snap-1", parcelId: PARCEL, inputFingerprint: "i", policyFingerprint: "p", assessment: {
    assessmentId: "a-1", caseId: "case-1", applicationReference: "REF-1", proposalVersion: "v1", verifiedFactSnapshotId: "snap-1",
    evaluatedAtUtc: "2026-12-25T00:00:00Z", overallStatus: "Cleared", officerRecommendationSummary: "Recommendation text.", requiredConditions: [],
    consolidatedFindings: [], regulatoryCheck: {}, conflictCheck: {}, earlyGovernanceCheck: {}, provenance: {} } },
});
const noop = () => undefined;
const render = (state: CaseScreeningState | null, over: Partial<ScreeningResultPanelProps> = {}) => renderToStaticMarkup(createElement(ScreeningResultPanel, {
  state, loading: false, running: false, error: null, notice: null, onRun: noop, onContinue: noop, showDemoContinue: false, onDemoContinue: noop, ...over,
}));
const runButton = (html: string) => html.match(/<button[^>]*>(?:Run screening|Running screening…)<\/button>/)?.[0] ?? "";

// ---- parcel id from the URL ----

test("A valid parcel GUID passes through (trimmed, lower case)", () => {
  assert.equal(parseParcelId(PARCEL), PARCEL);
  assert.equal(parseParcelId(`  ${PARCEL.toUpperCase()}  `), PARCEL);
});

test("A malformed or empty parcel id is ignored", () => {
  for (const bad of ["", "   ", "not-a-guid", "a906a3e5-3813-fb60-62b1-352231c09bc", `${PARCEL}0`, `{${PARCEL}}`, "12345", "a906a3e5381 3fb60-62b1-352231c09bc0",
    "00000000-0000-0000-0000-000000000000", null, undefined]) {
    assert.equal(parseParcelId(bad as string | null | undefined), undefined, String(bad));
  }
});

test("The case page reads ?parcelId= through the validator and passes it to the screening request", () => {
  const page = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url), "utf8");
  assert.match(page, /import \{ parseParcelId \} from "@\/modules\/workflow-governance\/services\/screeningParcel"/);
  assert.match(page, /parseParcelId\(new URLSearchParams\(window\.location\.search\)\.get\("parcelId"\)\)/);
  assert.match(page, /getCaseScreening\(caseId, undefined, screeningParcelId\)/);
  assert.match(page, /onParcelSubmit=\{setScreeningParcelId\}/);
});

// ---- the parcel input ----

test("With no parcel id on the case, the panel shows the parcel input", () => {
  const html = render(base(), { onParcelSubmit: noop });
  assert.match(html, /C1 parcel ID for this case/);
  assert.match(html, /id="screening-parcel-id"/);
  assert.match(html, /Use this parcel/);
});

test("With a parcel id on the case, or no handler, the panel does not show the input", () => {
  assert.doesNotMatch(render(base({ parcelId: PARCEL }), { onParcelSubmit: noop }), /screening-parcel-id/);
  assert.doesNotMatch(render(base()), /screening-parcel-id/);
  assert.doesNotMatch(render(null, { onParcelSubmit: noop }), /screening-parcel-id/);
});

// ---- the run request carries the parcel id ----

test("The run request body carries the parcel id and the snapshot and revision", async () => {
  const { screeningRunBody } = await import("../../src/modules/workflow-governance/services/caseScreeningApi");
  assert.deepEqual(screeningRunBody(base({ parcelId: PARCEL })), { verifiedFactSnapshotId: "snap-1", expectedCaseRevision: 3, parcelId: PARCEL });
  assert.equal(screeningRunBody(base()).parcelId, undefined);
});

test("The run uses the state as read, and a 409 re-read keeps the same parcel id", async () => {
  const state = base({ parcelId: PARCEL });
  let runWith: CaseScreeningState | undefined;
  let getArgs: unknown[] = [];
  const outcome = await runScreeningWithBlockFallback(state, {
    run: async (given) => { runWith = given; throw Object.assign(new Error("conflict"), { status: 409 }); },
    get: async (...args) => { getArgs = args; return base({ parcelId: PARCEL, status: "BlockedIncomplete", missingInputs: ["x"] }); },
  });
  assert.equal(runWith?.parcelId, PARCEL);
  assert.deepEqual(getArgs, ["case-1", "snap-1", PARCEL]);
  assert.equal(outcome.state.parcelId, PARCEL);
});

// ---- waiting for the run ----

test("While the run is in flight: a clear progress line, Run is disabled, the parcel input is disabled", () => {
  const html = render(base(), { running: true, onParcelSubmit: noop });
  assert.match(html, /role="status"[^>]*>Screening in progress, please wait\./);
  assert.match(runButton(html), /disabled/);
  assert.match(runButton(html), /Running screening…/);
  assert.match(html, /<input[^>]*id="screening-parcel-id"[^>]*disabled/);
});

test("After a successful run the progress line is gone and the result is shown", () => {
  const html = render(assessed(), { running: false });
  assert.doesNotMatch(html, /Screening in progress/);
  assert.match(html, /Cleared/);
  assert.doesNotMatch(runButton(html), /disabled/);
});

test("After a failed run the progress line is gone and a readable error is shown with Run available again", () => {
  const html = render(base({ parcelId: PARCEL }), { running: false, error: "Screening could not be completed. The service did not answer." });
  assert.doesNotMatch(html, /Screening in progress/);
  assert.match(html, /role="alert"[^>]*>Screening could not be completed\. The service did not answer\./);
  assert.doesNotMatch(runButton(html), /disabled/);
});

test("The page shows a readable message when the run fails", () => {
  const page = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url), "utf8");
  assert.match(page, /Screening could not be completed\. \$\{runError instanceof Error/);
  assert.match(page, /finally \{ setScreeningRunning\(false\); \}/);
});
