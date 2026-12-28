import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { ScreeningResultPanel, type ScreeningResultPanelProps } from "../../src/modules/workflow-governance/components/ScreeningResultPanel";
import { describeMissingInput, groupMissingInputs } from "../../src/modules/workflow-governance/services/screeningMissingInputs";
import {
  isDemoScreeningBypassEnabled,
  runScreeningWithBlockFallback,
  screeningCanContinue,
  screeningStepSummary,
  screeningView,
} from "../../src/modules/workflow-governance/services/screeningView";
import type { CaseScreeningState } from "../../src/modules/workflow-governance/types/caseScreening";

// The exact sentences the C3 screening service and adapter return (CaseScreeningService.cs, ConsolidatedCaseScreeningAdapter.cs).
const serverText = {
  association: "An authoritative case-to-parcel association is required. A parcel selected in the browser is not proof of that association.",
  evidenceSource: "A versioned authoritative governance/spatial review evidence source has not been connected.",
  parcelId: "Select the actual C1 parcel ID linked to this application; proposal location text is not a parcel identifier.",
  parcelHttp: "C1 parcel returned HTTP 503; spatial evidence is unavailable.",
  catalogue: "C4 approved active catalogue policy manifest/version is not configured; the legacy baseline cannot establish approval.",
  amount: "C4 screening input requires the verified fact 'investment_amount'. This is not a proposal-section requirement.",
  currency: "C4 screening input requires the verified fact 'investment_currency'. This is not a proposal-section requirement.",
  district: "C4 screening input requires the verified fact 'district'. This is not a proposal-section requirement.",
  snapshot: "A published, linked human-verified fact snapshot is required.",
  pageNumbers: "Every submitted verified fact requires its existing exact-version source page; page numbers will not be invented.",
  completenessA: "Supporting-document completeness has not been assessed. Run Check A using the applicable configured requirement set.",
  notConfigured: "Requirements not configured: the supporting-document assessment requirement set is unavailable.",
  contract: "C4 input contract is incomplete: investment amount could not be normalised.",
  supportingMissing: "A current, complete supporting-document assessment is required.",
  complaints: "Source-backed complaint/objection, occupation, dispute, inheritance and prior-activity evidence states are unavailable. Unknown cannot be sent to C4 as false.",
  concurrent: "Authoritative concurrent-application and adjacent-lease coverage is unavailable. An empty query or omitted array is not proof of no conflict.",
  overlap: "C1's parcel/constraints/relationships read contracts do not establish authoritative parcel-overlap clearance.",
};

const base = (over: Partial<CaseScreeningState> = {}): CaseScreeningState => ({
  caseId: "case-1", caseRevision: 3, verifiedFactSnapshotId: "snap-1", status: "ReadyForScreening", isCurrent: false, missingInputs: [], ...over,
});
const finding = (dimension: string, itemName: string, over: Record<string, unknown> = {}) =>
  ({ dimension, itemName, status: "Passed", details: `${itemName} details`, requiresHumanReview: false, isBlocking: false, ...over });
const assessed = (overallStatus: string, findings: ReturnType<typeof finding>[] = [], over: Partial<CaseScreeningState> = {}): CaseScreeningState => base({
  status: "Assessed", isCurrent: true,
  latestAssessment: { caseId: "case-1", snapshotId: "snap-1", inputFingerprint: "i", policyFingerprint: "p", assessment: {
    assessmentId: "a-1", caseId: "case-1", applicationReference: "REF-1", proposalVersion: "v1", verifiedFactSnapshotId: "snap-1",
    evaluatedAtUtc: "2026-12-23T00:00:00Z", overallStatus, officerRecommendationSummary: "Recommendation text.", requiredConditions: ["Condition one"],
    consolidatedFindings: findings, regulatoryCheck: {}, conflictCheck: {}, earlyGovernanceCheck: {}, provenance: {} } },
  ...over,
});

const noop = () => undefined;
const render = (state: CaseScreeningState | null, over: Partial<ScreeningResultPanelProps> = {}) => renderToStaticMarkup(createElement(ScreeningResultPanel, {
  state, loading: false, running: false, error: null, notice: null, onRun: noop, onContinue: noop, showDemoContinue: false, onDemoContinue: noop, ...over,
}));

// ---- who must supply each missing input ----

test("Each missing input says who must supply it", () => {
  const owner = (text: string) => describeMissingInput(text).owner;
  assert.equal(owner(serverText.association), "C1");
  assert.equal(owner(serverText.parcelId), "C1");
  assert.equal(owner(serverText.parcelHttp), "C1");
  assert.equal(owner(serverText.evidenceSource), "C4");
  assert.equal(owner(serverText.catalogue), "C4");
  assert.equal(owner(serverText.contract), "C4");
  assert.equal(owner(serverText.amount), "Officer");
  assert.equal(owner(serverText.currency), "Officer");
  assert.equal(owner(serverText.district), "Officer");
  assert.equal(owner(serverText.snapshot), "Officer");
  assert.equal(owner(serverText.pageNumbers), "Officer");
  assert.equal(owner(serverText.completenessA), "Officer");
  assert.equal(owner(serverText.notConfigured), "C3");
});

test("The investment amount and currency are explained in plain language and keep the server sentence", () => {
  const amount = describeMissingInput(serverText.amount);
  assert.equal(amount.title, "Investment amount is not verified");
  assert.match(amount.whatToDo, /proposal PDF/);
  assert.equal(amount.original, serverText.amount);
  assert.equal(describeMissingInput(serverText.currency).title, "Investment currency is not verified");
  assert.equal(describeMissingInput(serverText.district).title, "District is not verified");
});

test("An unrecognised sentence is still shown word for word and is not hidden", () => {
  const described = describeMissingInput("Something new the server now says.");
  assert.equal(described.owner, "C3");
  assert.equal(described.original, "Something new the server now says.");
});

test("Missing inputs are grouped by owner with the officer's items first and blanks dropped", () => {
  const groups = groupMissingInputs([serverText.catalogue, serverText.association, serverText.amount, "  ", serverText.currency, serverText.notConfigured]);
  assert.deepEqual(groups.map((group) => group.owner), ["Officer", "C3", "C1", "C4"]);
  assert.equal(groups[0].items.length, 2);
  assert.deepEqual(groups.map((group) => group.label), ["DS officer", "This case (C3)", "C1 spatial team", "C4 governance team"]);
  assert.deepEqual(groupMissingInputs([]), []);
  assert.deepEqual(groupMissingInputs(null), []);
});

// ---- what C3 may say about each state ----

test("Each screening state maps to an honest view", () => {
  assert.equal(screeningView(null), null);
  assert.equal(screeningView(base())?.kind, "notRun");
  assert.equal(screeningView(base({ status: "Pending" }))?.kind, "pending");
  assert.equal(screeningView(base({ status: "BlockedIncomplete", missingInputs: [serverText.amount] }))?.kind, "blockedMissing");
  assert.equal(screeningView(base({ status: "Stale", isCurrent: false, latestAssessment: assessed("Cleared").latestAssessment }))?.kind, "stale");
  assert.equal(screeningView(assessed("Cleared"))?.kind, "cleared");
  assert.equal(screeningView(assessed("RequiresReview"))?.kind, "advisory");
  assert.equal(screeningView(assessed("RecommendedWithConditions"))?.kind, "advisory");
  assert.equal(screeningView(assessed("Blocked"))?.kind, "blockedFindings");
  assert.equal(screeningView(assessed("InsufficientInformation"))?.kind, "insufficient");
  assert.equal(screeningView(assessed("SomethingNew"))?.kind, "blockedFindings");
});

test("Missing inputs always win: a stored result never makes a blocked case look cleared", () => {
  const view = screeningView({ ...assessed("Cleared"), status: "BlockedIncomplete", missingInputs: [serverText.association] });
  assert.equal(view?.kind, "blockedMissing");
  assert.equal(view?.canContinue, false);
});

test("Only a current, cleared result with no blocking finding can continue", () => {
  assert.equal(screeningCanContinue(assessed("Cleared")), true);
  assert.equal(screeningCanContinue(null), false);
  assert.equal(screeningCanContinue(base()), false);
  assert.equal(screeningCanContinue(assessed("RequiresReview")), false);
  assert.equal(screeningCanContinue(assessed("RecommendedWithConditions")), false);
  assert.equal(screeningCanContinue(assessed("InsufficientInformation")), false);
  assert.equal(screeningCanContinue(assessed("Blocked")), false);
  assert.equal(screeningCanContinue(assessed("Cleared", [finding("Regulatory", "Rule 9", { isBlocking: true })])), false);
  assert.equal(screeningCanContinue(assessed("Cleared", [], { isCurrent: false })), false);
  assert.equal(screeningCanContinue(assessed("Cleared", [], { status: "Stale" })), false);
});

test("The step summary never claims a pass without a cleared result", () => {
  assert.equal(screeningStepSummary(assessed("Cleared"), false), "Screening cleared");
  assert.equal(screeningStepSummary(null, false), "Review screening results");
  assert.equal(screeningStepSummary(base({ status: "BlockedIncomplete", missingInputs: ["x"] }), false), "Inputs missing");
  assert.equal(screeningStepSummary(base(), false), "Not run");
  assert.equal(screeningStepSummary(assessed("RequiresReview"), false), "Needs review");
  assert.equal(screeningStepSummary(base(), true), "Skipped (demo only)");
  assert.doesNotMatch(screeningStepSummary(base(), true), /passed|cleared/i);
});

// ---- the demo button flag ----

test("The demo bypass is on only when the development flag is exactly true", () => {
  assert.equal(isDemoScreeningBypassEnabled("true"), true);
  assert.equal(isDemoScreeningBypassEnabled("false"), false);
  assert.equal(isDemoScreeningBypassEnabled("TRUE"), false);
  assert.equal(isDemoScreeningBypassEnabled("1"), false);
  assert.equal(isDemoScreeningBypassEnabled(""), false);
  assert.equal(isDemoScreeningBypassEnabled(undefined), false);
});

test("The default flag value comes from the literal NEXT_PUBLIC variable so the browser build can inline it", () => {
  const source = readFileSync(new URL("../../src/modules/workflow-governance/services/screeningView.ts", import.meta.url), "utf8");
  assert.match(source, /process\.env\.NEXT_PUBLIC_WORKFLOW_GOVERNANCE_DEV_AUTH/);
});

// ---- running screening and the 409 answer ----

class HttpError extends Error { constructor(readonly status: number, message: string) { super(message); } }

test("A successful run returns the new state with no notice", async () => {
  const done = assessed("Cleared");
  const outcome = await runScreeningWithBlockFallback(base(), { run: async () => done, get: async () => { throw new Error("must not be called"); } });
  assert.equal(outcome.state, done);
  assert.equal(outcome.notice, null);
});

test("A 409 reads the state again and shows the missing inputs readably", async () => {
  const requested: unknown[] = [];
  const blocked = base({ status: "BlockedIncomplete", missingInputs: [serverText.amount, serverText.association] });
  const outcome = await runScreeningWithBlockFallback(base({ parcelId: "parcel-9" }), {
    run: async () => { throw new HttpError(409, "Screening blocked / incomplete"); },
    get: async (...args) => { requested.push(args); return blocked; },
  });
  assert.deepEqual(requested, [["case-1", "snap-1", "parcel-9"]]);
  assert.equal(outcome.state, blocked);
  assert.match(outcome.notice ?? "", /not run because some inputs are missing/);
  const html = render(outcome.state, { notice: outcome.notice });
  assert.match(html, /Investment amount is not verified/);
  assert.match(html, /Needed from: C1 spatial team/);
});

test("A 409 that is a changed case (not missing inputs) says so and shows the fresh state", async () => {
  const fresh = base({ caseRevision: 4 });
  const outcome = await runScreeningWithBlockFallback(base(), { run: async () => { throw new HttpError(409, "conflict"); }, get: async () => fresh });
  assert.equal(outcome.state, fresh);
  assert.match(outcome.notice ?? "", /case changed/);
});

test("Any other failure is passed on to the page, not swallowed", async () => {
  await assert.rejects(runScreeningWithBlockFallback(base(), { run: async () => { throw new HttpError(500, "boom"); }, get: async () => base() }), /boom/);
  await assert.rejects(runScreeningWithBlockFallback(base(), { run: async () => { throw new Error("network"); }, get: async () => base() }), /network/);
});

// ---- the panel shows each state ----

test("Panel: not run", () => {
  const html = render(base());
  assert.match(html, /data-screening-state="notRun"/);
  assert.match(html, /Screening not run/);
  assert.match(html, /Run screening/);
  assert.doesNotMatch(html, /Continue to Workflow|Missing inputs/);
});

test("Panel: blocked lists each missing input with who must supply it", () => {
  const html = render(base({ status: "BlockedIncomplete", missingInputs: [serverText.association, serverText.evidenceSource, serverText.amount, serverText.currency, serverText.catalogue] }));
  assert.match(html, /data-screening-state="blockedMissing"/);
  assert.match(html, /Screening cannot run yet/);
  assert.match(html, /Missing inputs \(5\)/);
  assert.match(html, /Needed from: DS officer/);
  assert.match(html, /Needed from: C1 spatial team/);
  assert.match(html, /Needed from: C4 governance team/);
  assert.match(html, /Investment amount is not verified/);
  assert.match(html, /Investment currency is not verified/);
  assert.match(html, /No trusted link between this case and a parcel/);
  assert.match(html, /C4 regulatory catalogue is not approved/);
  assert.doesNotMatch(html, /Continue to Workflow/);
});

test("Panel: cleared shows the findings by section and offers Continue to Workflow", () => {
  const html = render(assessed("Cleared", [finding("Regulatory", "Zoning rule"), finding("Conflict", "Boundary overlap"), finding("EarlyGovernance", "Early check")]));
  assert.match(html, /data-screening-state="cleared"/);
  assert.match(html, /Screening cleared/);
  assert.match(html, /Continue to Workflow/);
  assert.match(html, /Recommendation text\./);
  assert.match(html, /Condition one/);
  assert.match(html, /Zoning rule/);
  assert.match(html, /Boundary overlap/);
  assert.match(html, /aria-label="Screening sections"/);
});

test("Panel: requires review shows the result but offers no way to continue", () => {
  const html = render(assessed("RequiresReview", [finding("Regulatory", "Zoning rule", { requiresHumanReview: true })]));
  assert.match(html, /data-screening-state="advisory"/);
  assert.match(html, /Needs review before continuing/);
  assert.match(html, /Zoning rule/);
  assert.doesNotMatch(html, /Continue to Workflow/);
});

test("Panel: blocked by a finding, out of date, insufficient and pending are each labelled", () => {
  assert.match(render(assessed("Blocked", [finding("Regulatory", "Rule", { isBlocking: true })])), /Screening blocked this application/);
  assert.match(render(assessed("Cleared", [], { status: "Stale", isCurrent: false })), /Screening result is out of date/);
  assert.match(render(assessed("InsufficientInformation")), /More information is needed/);
  assert.match(render(base({ status: "Pending" })), /Screening requested/);
});

test("Panel: loading, errors and a missing snapshot are shown, and Run is disabled when it cannot work", () => {
  assert.match(render(null, { loading: true }), /Loading the screening state/);
  assert.match(render(base(), { error: "The server is not reachable." }), /role="alert"[^>]*>The server is not reachable\./);
  const noSnapshot = render(base({ verifiedFactSnapshotId: undefined }));
  assert.match(noSnapshot, /no verified fact snapshot yet/);
  assert.match(noSnapshot, /<button[^>]*disabled=""[^>]*>Run screening/);
  assert.match(render(base(), { running: true }), /<button[^>]*disabled=""[^>]*>Running screening/);
  assert.doesNotMatch(render(base()), /<button[^>]*disabled=""[^>]*>Run screening/);
});

test("Panel: demonstration spatial data is labelled", () => {
  const html = render(base({ isDevelopmentSpatialMock: true, spatialProvenanceLabel: "Development parcel sample 4" }));
  assert.match(html, /Demonstration spatial input/);
  assert.match(html, /Development parcel sample 4/);
});

test("Panel: the demo-only button appears only when the flag is on and the case is not cleared", () => {
  const demo = /Continue without screening \(demo only\)/;
  assert.doesNotMatch(render(base({ status: "BlockedIncomplete", missingInputs: ["x"] }), { showDemoContinue: false }), demo);
  assert.match(render(base({ status: "BlockedIncomplete", missingInputs: ["x"] }), { showDemoContinue: true }), demo);
  assert.match(render(assessed("RequiresReview"), { showDemoContinue: true }), demo);
  assert.match(render(null, { showDemoContinue: true }), demo);
  assert.doesNotMatch(render(assessed("Cleared"), { showDemoContinue: true }), demo);
  assert.match(render(base(), { showDemoContinue: true }), /records nothing/);
});

// ---- how the page uses it ----

const pageSource = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url), "utf8");

test("The case page no longer uses the mock result or a browser-stored pass", () => {
  assert.doesNotMatch(pageSource, /mockGovernanceScreening|pp1MockGovernanceScreening|screeningStorageKey/);
  assert.doesNotMatch(pageSource, /localStorage[^;\n]*screening|screening[^;\n]*localStorage/i);
  assert.doesNotMatch(pageSource, /Passed &amp; Verified|No issues identified|Overall Result/);
});

test("The case page reads and runs the real screening, and the demo button follows the flag", () => {
  assert.match(pageSource, /import \{ ScreeningResultPanel \} from "@\/modules\/workflow-governance\/components\/ScreeningResultPanel"/);
  // The optional ?parcelId= (validated) is passed as the third argument; with none it is undefined.
  assert.match(pageSource, /getCaseScreening\(caseId, undefined, screeningParcelId\)/);
  assert.match(pageSource, /runScreeningWithBlockFallback\(screeningState, \{ run: runCaseScreening, get: getCaseScreening \}\)/);
  assert.match(pageSource, /const screeningPassed = screeningCanContinue\(screeningState\) \|\| demoContinue/);
  assert.match(pageSource, /showDemoContinue=\{isDemoScreeningBypassEnabled\(\)\}/);
  // The demo bypass lives only in memory.
  assert.match(pageSource, /const \[demoContinue, setDemoContinue\] = useState\(false\)/);
});

test("The panel is C3-owned code: it does not import from, or change, the component-04 folder", () => {
  for (const file of ["components/ScreeningResultPanel.tsx", "services/screeningView.ts", "services/screeningMissingInputs.ts"]) {
    const source = readFileSync(new URL(`../../src/modules/workflow-governance/${file}`, import.meta.url), "utf8");
    assert.doesNotMatch(source, /component-04/, file);
  }
});

test("The four inputs C3 reports itself get specific plain titles, keep the server sentence, and stay in the C3 group", () => {
  const expected: [keyof typeof serverText, string][] = [
    ["supportingMissing", "Supporting-document assessment is missing or not complete"],
    ["complaints", "Complaint, occupation and dispute evidence is not available"],
    ["concurrent", "Concurrent-application and adjacent-lease coverage is not available"],
    ["overlap", "Parcel-overlap clearance is not established"],
  ];
  for (const [key, title] of expected) {
    const described = describeMissingInput(serverText[key]);
    assert.equal(described.title, title);
    assert.notEqual(described.title, "Another input is missing");
    assert.equal(described.owner, "C3");
    assert.equal(described.original, serverText[key]);     // the server's detail line is unchanged
    assert.ok(described.whatToDo.length > 20 && described.whatToDo !== "See the detail below.");
  }
  const groups = groupMissingInputs(expected.map(([key]) => serverText[key]));
  assert.deepEqual(groups.map(g => g.owner), ["C3"]);
  assert.equal(groups[0].items.length, 4);
});

test("A sentence no rule knows is still shown word for word under the generic title", () => {
  const described = describeMissingInput("Something new the server invented.");
  assert.equal(described.title, "Another input is missing");
  assert.equal(described.original, "Something new the server invented.");
});
