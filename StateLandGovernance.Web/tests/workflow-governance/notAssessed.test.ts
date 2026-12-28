import { test } from "node:test";
import { readFileSync } from "node:fs";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { ScreeningDecisionNotice } from "../../src/modules/workflow-governance/components/ScreeningDecisionNotice";
import { CommissionerReviewPanel } from "../../src/modules/workflow-governance/components/CommissionerReviewPanel";
import { decisionView } from "../../src/modules/workflow-governance/services/screeningDecisionView";
import type { CaseScreeningState, ScreeningDecision } from "../../src/modules/workflow-governance/types/caseScreening";

// Stage U: synthetic data only. A "Clear" that came from missing input is shown as "Not assessed", never as satisfied.
const NO_SPATIAL = "Not assessed: no C1 spatial evidence";
const decision = (over: Partial<ScreeningDecision> = {}): ScreeningDecision => ({
  kind: "CommissionerReview", assessmentId: "a-1", reasonCode: "NO_SPATIAL_EVIDENCE", reason: `${NO_SPATIAL}. The Land Commissioner decides with that knowledge.`,
  conditions: [], missingRuleInputs: [], ruleCodes: [], applicabilityPendingConfirmation: true,
  notAssessed: [`Parcel Overlap Check: ${NO_SPATIAL}`, `Existing Lease Conflict: ${NO_SPATIAL}`], ...over,
});
const state = (d: ScreeningDecision): CaseScreeningState =>
  ({ caseId: "c", caseRevision: 1, verifiedFactSnapshotId: "s", status: "Assessed", isCurrent: true, missingInputs: [], decision: d });

test("the officer view lists the unassessed checks with the Not assessed wording", () => {
  const html = renderToStaticMarkup(createElement(ScreeningDecisionNotice, { state: state(decision()) }));
  assert.match(html, /data-screening-decision="CommissionerReview"/);
  assert.match(html, /data-not-assessed/); assert.match(html, /Parcel Overlap Check: Not assessed: no C1 spatial evidence/);
  assert.match(html, /not counted as satisfied/);
});

test("a decision with nothing unassessed shows no Not assessed block", () => {
  const html = renderToStaticMarkup(createElement(ScreeningDecisionNotice, { state: state(decision({ kind: "Cleared", reasonCode: "C4_CLEARED", reason: "ok", notAssessed: [] })) }));
  assert.doesNotMatch(html, /data-not-assessed/);
  assert.deepEqual(decisionView(decision({ notAssessed: null }))?.notAssessed, []);
});

test("the Commissioner panel names the unassessed checks when there is no C1 spatial evidence", () => {
  const review = { processReference: "P-1", startedAt: "2026-12-29", isOpen: true, referrals: [], auditEntries: [], audit: [] } as never;
  const html = renderToStaticMarkup(createElement(CommissionerReviewPanel, { review, noC1SpatialEvidence: true }));
  assert.match(html, /data-no-c1-spatial-evidence/); assert.match(html, /Not assessed: parcel overlap and existing-lease checks/);
});

test("the screening panel replaces a finding's Clear with Not assessed, and the applicant tracking page never reads it", () => {
  const panel = readFileSync("src/modules/workflow-governance/components/ScreeningResultPanel.tsx", "utf8");
  assert.match(panel, /notAssessedByItem\.has\(finding\.itemName\) \? "Not assessed"/);
  assert.match(panel, /notAssessedByItem\.get\(finding\.itemName\) \?\? finding\.details/);
  const applicant = readFileSync("src/app/workflow-governance/applicant/tracking/[reference]/page.tsx", "utf8");
  assert.doesNotMatch(applicant, /notAssessed|Not assessed|NO_SPATIAL_EVIDENCE|spatial/i);
});
