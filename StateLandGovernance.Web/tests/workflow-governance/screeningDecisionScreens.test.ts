import { test } from "node:test";
import { readFileSync } from "node:fs";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { ScreeningDecisionNotice } from "../../src/modules/workflow-governance/components/ScreeningDecisionNotice";
import { CommissionerReviewPanel } from "../../src/modules/workflow-governance/components/CommissionerReviewPanel";
import { ApplicantStatusLine } from "../../src/modules/workflow-governance/components/ApplicantStatusLine";
import { acknowledgementReasonProblem, acknowledgementStatus, decisionView, usesNonDefaultApplicability } from "../../src/modules/workflow-governance/services/screeningDecisionView";
import { auditEntries, referralConditions, releaseBody, releaseReasonProblem, type CommissionerReview } from "../../src/modules/workflow-governance/services/commissionerReview";
import { extentAcknowledgementBody, extentAcknowledgementPath } from "../../src/modules/workflow-governance/services/extentAcknowledgementApi";
import type { CaseScreeningState, ScreeningDecision } from "../../src/modules/workflow-governance/types/caseScreening";

const base = (over: Partial<CaseScreeningState> = {}): CaseScreeningState => ({
  caseId: "case-1", caseRevision: 3, verifiedFactSnapshotId: "snap-1", parcelId: "parcel-1", status: "Assessed", isCurrent: true, missingInputs: [], ...over,
});
const decision = (over: Partial<ScreeningDecision> = {}): ScreeningDecision => ({
  kind: "Cleared", assessmentId: "a-1", reasonCode: "C4_CLEARED", reason: "Every applicable rule is satisfied.", conditions: [], missingRuleInputs: [],
  ruleCodes: [], applicabilityPendingConfirmation: true, ...over,
});
const render = (state: CaseScreeningState | null, extra: Record<string, unknown> = {}) =>
  renderToStaticMarkup(createElement(ScreeningDecisionNotice, { state, ...extra }));

test("each decision shows its title, who acts next, and the reason", () => {
  const cleared = render(base({ decision: decision() }));
  assert.match(cleared, /data-screening-decision="Cleared"/); assert.match(cleared, /Cleared: the workflow can continue/); assert.match(cleared, /Every applicable rule is satisfied/);
  const need = render(base({ decision: decision({ kind: "NeedsMoreInformation", reason: "2 applicable rule(s) lack the input C4 needs.", missingRuleInputs: ["NPD-FIN-001: Investment amount is missing."] }) }));
  assert.match(need, /data-screening-decision="NeedsMoreInformation"/); assert.match(need, /More information is needed/);
  assert.match(need, /Commissioner is not asked/); assert.match(need, /NPD-FIN-001: Investment amount is missing\./);
  const referred = render(base({ decision: decision({ kind: "CommissionerReview", reasonCode: "C4_BLOCKED", reason: "C4 screening needs the Commissioner's review: NPD-ECO-001 NonCompliant." }) }));
  assert.match(referred, /data-screening-decision="CommissionerReview"/); assert.match(referred, /Referred to the Land Commissioner/); assert.match(referred, /NPD-ECO-001 NonCompliant/);
});

test("conditions are shown as notes that are not applied", () => {
  const html = render(base({ decision: decision({ kind: "CommissionerReview", conditions: ["Lessee must file a drainage plan."] }) }));
  assert.match(html, /notes only, not applied/); assert.match(html, /Lessee must file a drainage plan\./);
});

test("no decision means no decision block, and a null state renders nothing", () => {
  assert.doesNotMatch(render(base()), /data-screening-decision/);
  assert.equal(render(null), "");
  assert.equal(decisionView(null), null);
});

test("the demo applicability banner shows only for a non-default profile", () => {
  const demo = render(base({ applicabilityProfile: "demo", applicabilityLabel: "DEMO CONFIGURATION, APPLICABILITY NOT YET CONFIRMED BY MR. T. GALAPPATHTHI" }));
  assert.match(demo, /Demo applicability profile in use/); assert.match(demo, /NOT YET CONFIRMED BY MR\. T\. GALAPPATHTHI/);
  assert.doesNotMatch(render(base({ applicabilityProfile: "default", applicabilityLabel: "x" })), /Demo applicability profile in use/);
  assert.doesNotMatch(render(base()), /Demo applicability profile in use/);
  assert.equal(usesNonDefaultApplicability(base({ applicabilityProfile: "Default" })), false);
  assert.equal(usesNonDefaultApplicability(base({ applicabilityProfile: "demo" })), true);
});

test("the acknowledgement form appears when needed or stale, shows who and when after saving, and enforces the reason length", () => {
  const needed = base({ extentAcknowledgementRequired: true, missingInputs: ["Proposal extent 6.8797 ha differs ... An officer must acknowledge the difference, with a reason, before screening."] });
  assert.equal(acknowledgementStatus(needed), "needed");
  assert.match(render(needed, { onAcknowledge: () => {} }), /data-extent-acknowledgement="needed"/);
  assert.doesNotMatch(render(needed), /Acknowledge the extent difference/);   // no handler: no form
  const stale = base({ extentAcknowledgementRequired: true, missingInputs: ["... An officer must acknowledge the difference ..."], notes: ["An earlier acknowledgement no longer applies because the verified facts or the parcel changed. Acknowledge again."] });
  assert.equal(acknowledgementStatus(stale), "stale");
  const staleHtml = render(stale, { onAcknowledge: () => {} });
  assert.match(staleHtml, /The earlier acknowledgement is stale/); assert.match(staleHtml, /data-extent-acknowledgement="stale"/);
  const saved = base({ extentAcknowledgementRequired: true, notes: ["Proposal extent 6.8797 ha differs ... Acknowledged by officer 44fe5f4d on 2026-12-28 13:54:32Z: partial lease."] });
  assert.equal(acknowledgementStatus(saved), "acknowledged");
  const savedHtml = render(saved, { onAcknowledge: () => {} });
  assert.match(savedHtml, /Acknowledged by officer 44fe5f4d on 2026-12-28 13:54:32Z/); assert.doesNotMatch(savedHtml, /Acknowledge the difference<\/button>/);
  assert.match(render(needed, { onAcknowledge: () => {}, acknowledgeError: "Only the officer assigned to this case can save it." }), /Only the officer assigned/);
});

test("the acknowledgement reason needs at least 10 characters, and the request body carries the snapshot and parcel", () => {
  assert.match(acknowledgementReasonProblem("short")!, /at least 10/);
  assert.equal(acknowledgementReasonProblem("a reason that is long enough"), null);
  assert.match(acknowledgementReasonProblem("x".repeat(501))!, /under 500/);
  assert.deepEqual(extentAcknowledgementBody(base(), "  a reason that is long enough  "), { verifiedFactSnapshotId: "snap-1", reason: "a reason that is long enough", parcelId: "parcel-1" });
  assert.equal(extentAcknowledgementPath("c 1"), "/api/workflow-governance/cases/c%201/screening/extent-acknowledgement");
});

const review = (over: Partial<CommissionerReview> = {}): CommissionerReview => ({
  id: "r-1", processReference: "commissioner-review:r-1", isOpen: true, startedAt: "2026-12-28T10:00:00Z",
  referrals: [{ id: "f-1", referredAt: "2026-12-28T10:00:00Z", source: "ScreeningDecision", referredBy: "system:screening-decision:a-1", reasonCode: "C4_BLOCKED",
    reason: "C4 screening needs the Commissioner's review: NPD-ECO-001 NonCompliant.",
    evidenceReferences: ["assessment:a-1", "rule:NPD-ECO-001", "condition:Lessee must file a plan."] }], ...over,
});
const renderReview = (r: CommissionerReview | null, extra: Record<string, unknown> = {}) => renderToStaticMarkup(createElement(CommissionerReviewPanel, { review: r, ...extra }));

test("the Commissioner panel shows the reason, the conditions as notes, the audit entries and a release control", () => {
  const html = renderReview(review(), { onRelease: () => {} });
  assert.match(html, /data-commissioner-review="open"/); assert.match(html, /Held for the Land Commissioner/);
  assert.match(html, /NPD-ECO-001 NonCompliant/); assert.match(html, /never applied automatically/); assert.match(html, /Lessee must file a plan\./);
  assert.match(html, /Referred by system:screening-decision:a-1/); assert.match(html, /Release the case/); assert.match(html, /CommissionerReviewer capability/);
  assert.deepEqual(referralConditions(review().referrals[0]), ["Lessee must file a plan."]);
});

test("a released review shows the release in the audit and offers no release control; a refusal is shown", () => {
  const released = review({ isOpen: false, releasedAt: "2026-12-28T11:00:00Z", releasedBy: "c-1", releaseReason: "Reviewed; conditions noted." });
  const html = renderReview(released, { onRelease: () => {} });
  assert.match(html, /data-commissioner-review="released"/); assert.match(html, /Released by c-1: Reviewed; conditions noted\./); assert.doesNotMatch(html, /aria-label="Release the case"/);
  assert.equal(auditEntries(released).length, 2);
  assert.match(renderReview(review(), { onRelease: () => {}, releaseError: "Required access or assignment" }), /Required access or assignment/);
  assert.equal(renderReview(null), ""); assert.equal(renderReview(undefined as never), "");
});

test("the release reason is required and the body carries the execution revision", () => {
  assert.match(releaseReasonProblem("  ")!, /Write why/); assert.equal(releaseReasonProblem("fine"), null);
  assert.deepEqual(releaseBody(7, " ok "), { expectedExecutionRevision: 7, reason: "ok" });
});

test("the applicant sees one status line and never a finding, a rule code or a reason", () => {
  const html = renderToStaticMarkup(createElement(ApplicantStatusLine, { statusLine: "Under review by the Land Commissioner" }));
  assert.match(html, /Under review by the Land Commissioner/);
  assert.doesNotMatch(html, /NPD-|C4_|LEASE-|finding|NonCompliant|reason/i);
  assert.equal(renderToStaticMarkup(createElement(ApplicantStatusLine, { statusLine: null })), "");
  assert.equal(renderToStaticMarkup(createElement(ApplicantStatusLine, { statusLine: "  " })), "");
});

test("the applicant tracking type and page expose no screening finding, rule code or reason", () => {
  const types = readFileSync(new URL("../../src/modules/workflow-governance/types/caseManagement.ts", import.meta.url), "utf8");
  const dto = /export interface ApplicantCaseTrackingDto \{[\s\S]*?\n\}/.exec(types)![0];
  const fields = dto.split("\n").filter((line) => !line.trim().startsWith("/**") && !line.trim().startsWith("*")).join("\n");
  assert.match(fields, /statusLine\?: string \| null/);
  assert.doesNotMatch(fields, /finding|screening|reasonCode|decision|ruleCode|condition|referral/i);
  const page = readFileSync(new URL("../../src/app/workflow-governance/applicant/tracking/[reference]/page.tsx", import.meta.url), "utf8");
  assert.doesNotMatch(page, /consolidatedFindings|reasonCode|NPD-|C4_|commissionerReview|ScreeningDecision/);
  assert.match(page, /ApplicantStatusLine/);
});
