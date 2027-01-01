import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { ScreeningResultPanel, type ScreeningResultPanelProps } from "../../src/modules/workflow-governance/components/ScreeningResultPanel";
import { CommissionerReviewPanel } from "../../src/modules/workflow-governance/components/CommissionerReviewPanel";
import { ScreeningDecisionNotice } from "../../src/modules/workflow-governance/components/ScreeningDecisionNotice";
import { declareNotCoveredBody, notCoveredReasonProblem, parcelLinkState, NO_C1_SPATIAL_EVIDENCE_LABEL, type ParcelLinkState } from "../../src/modules/workflow-governance/services/parcelLinkApi";
import type { CaseScreeningState } from "../../src/modules/workflow-governance/types/caseScreening";
import type { CommissionerReview } from "../../src/modules/workflow-governance/services/commissionerReview";

const OFFICER = "11111111-1111-4111-8111-111111111111";
const state = (over: Partial<CaseScreeningState> = {}): CaseScreeningState => ({
  caseId: "case-1", caseRevision: 3, verifiedFactSnapshotId: "snap-1", status: "ReadyForScreening", isCurrent: false, missingInputs: [], ...over,
});
const none = (): ParcelLinkState => ({ caseId: "case-1", revision: 0, history: [], active: null, state: "None" });
const declared = (stale = false): ParcelLinkState => ({ caseId: "case-1", revision: 1, history: [], active: null, state: stale ? "NotCoveredStale" : "NotCoveredByC1",
  notCovered: { linkId: "l-1", declaredByActorId: OFFICER, declaredAtUtc: "2026-12-28T06:34:43Z", reason: "C1 has no cadastral record.", boundSnapshotId: "snap-1", stale } });
const confirmed = (): ParcelLinkState => ({ caseId: "case-1", revision: 1, history: [], state: "ParcelConfirmed",
  active: { linkId: "l-2", parcelId: "p-1", confirmedByActorId: OFFICER, confirmedAtUtc: "2026-12-26T06:34:43Z", reason: "deed", source: "OfficerConfirmed" } });
const noop = () => undefined;
const render = (s: CaseScreeningState | null, over: Partial<ScreeningResultPanelProps> = {}) => renderToStaticMarkup(createElement(ScreeningResultPanel, {
  state: s, loading: false, running: false, error: null, notice: null, onRun: noop, onContinue: noop, showDemoContinue: false, onDemoContinue: noop, ...over,
}));

test("the three states are read from the server, and older servers without a state field still work", () => {
  assert.equal(parcelLinkState(null), "None");
  assert.equal(parcelLinkState(none()), "None");
  assert.equal(parcelLinkState(confirmed()), "ParcelConfirmed");
  assert.equal(parcelLinkState(declared()), "NotCoveredByC1");
  assert.equal(parcelLinkState(declared(true)), "NotCoveredStale");
  assert.equal(parcelLinkState({ caseId: "c", revision: 1, history: [], active: confirmed().active }), "ParcelConfirmed");
});

test("with neither state the officer is offered the 'C1 has no parcel' action with a reason field", () => {
  const html = render(state(), { parcelLink: none(), onDeclareNotCovered: noop });
  assert.match(html, /data-parcel-link="declare-not-covered"/); assert.match(html, /C1 has no parcel for this proposal/); assert.match(html, /Why does C1 hold no parcel/);
  assert.doesNotMatch(html, new RegExp(`aria-label="${NO_C1_SPATIAL_EVIDENCE_LABEL}"`));
});

test("without the handler (not the assigned officer) no declaration action is shown", () => {
  assert.doesNotMatch(render(state(), { parcelLink: none() }), /declare-not-covered/);
});

test("a declared case shows the No C1 spatial evidence label, the reason and who declared it", () => {
  const html = render(state(), { parcelLink: declared(), onDeclareNotCovered: noop });
  assert.match(html, /data-parcel-link="not-covered"/); assert.match(html, /No C1 spatial evidence/); assert.match(html, /C1 has no cadastral record\./); assert.match(html, new RegExp(OFFICER));
  assert.doesNotMatch(html, /declare-not-covered/);
});

test("a stale declaration says the facts changed and offers to declare again", () => {
  const html = render(state(), { parcelLink: declared(true), onDeclareNotCovered: noop });
  assert.match(html, /data-parcel-link="not-covered-stale"/); assert.match(html, /verified facts changed/); assert.match(html, /declare-not-covered/);
});

test("a confirmed parcel is unchanged: no label and no declaration action", () => {
  const html = render(state({ parcelId: "p-1", parcelConfirmed: true }), { parcelLink: confirmed(), onDeclareNotCovered: noop });
  assert.match(html, /data-parcel-link="confirmed"/); assert.doesNotMatch(html, /No C1 spatial evidence/); assert.doesNotMatch(html, /declare-not-covered/);
});

test("the reason needs ten characters and the body carries the revision", () => {
  assert.match(notCoveredReasonProblem("")!, /Write why/); assert.match(notCoveredReasonProblem("too short")!, /at least 10/); assert.equal(notCoveredReasonProblem("C1 has no parcel here."), null);
  assert.deepEqual(declareNotCoveredBody("  C1 has no parcel here.  ", declared()), { reason: "C1 has no parcel here.", expectedRevision: 1 });
  assert.deepEqual(declareNotCoveredBody("C1 has no parcel here.", null), { reason: "C1 has no parcel here.", expectedRevision: 0 });
});

test("the Commissioner review shows the label only when the case has no C1 parcel", () => {
  const review = { isOpen: true, processReference: "P-1", startedAt: "2026-12-28", referrals: [], auditTrail: [] } as unknown as CommissionerReview;
  const on = renderToStaticMarkup(createElement(CommissionerReviewPanel, { review, noC1SpatialEvidence: true }));
  const off = renderToStaticMarkup(createElement(CommissionerReviewPanel, { review }));
  assert.match(on, /data-no-c1-spatial-evidence/); assert.match(on, /No C1 spatial evidence/); assert.doesNotMatch(off, /No C1 spatial evidence/);
});

test("items C4 leaves to another office are listed for the officer and do not hold the case", () => {
  const html = renderToStaticMarkup(createElement(ScreeningDecisionNotice, { state: state({ status: "Assessed", isCurrent: true, decision: {
    kind: "Cleared", assessmentId: "a-1", reasonCode: "C4_CLEARED", reason: "ok", conditions: [], missingRuleInputs: [], ruleCodes: [], applicabilityPendingConfirmation: true,
    confirmedOutsideScreening: ["Applicant Eligibility: the officer confirms separately", "Allocation Route: the Land Commissioner's office confirms"] } }) }));
  assert.match(html, /Confirmed outside this screening/); assert.match(html, /Applicant Eligibility/); assert.match(html, /Allocation Route/);
});
