import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { ScreeningResultPanel, type ScreeningResultPanelProps } from "../../src/modules/workflow-governance/components/ScreeningResultPanel";
import { confirmParcelLinkBody, formatConfirmedAt, parcelLinkReasonProblem, PARCEL_LINK_REASON_MAX, type ParcelLinkState } from "../../src/modules/workflow-governance/services/parcelLinkApi";
import type { CaseScreeningState } from "../../src/modules/workflow-governance/types/caseScreening";

const PARCEL = "a906a3e5-3813-fb60-62b1-352231c09bc0";
const OFFICER = "11111111-1111-4111-8111-111111111111";
const state = (over: Partial<CaseScreeningState> = {}): CaseScreeningState => ({
  caseId: "case-1", caseRevision: 3, verifiedFactSnapshotId: "snap-1", status: "ReadyForScreening", isCurrent: false, missingInputs: [], ...over,
});
const link = (over: Partial<ParcelLinkState> = {}): ParcelLinkState => ({
  caseId: "case-1", revision: 1, history: [],
  active: { linkId: "l-1", parcelId: PARCEL, confirmedByActorId: OFFICER, confirmedAtUtc: "2026-12-26T06:34:43Z", reason: "Matches the title deed", source: "OfficerConfirmed" },
  ...over,
});
const noop = () => undefined;
const render = (s: CaseScreeningState | null, over: Partial<ScreeningResultPanelProps> = {}) => renderToStaticMarkup(createElement(ScreeningResultPanel, {
  state: s, loading: false, running: false, error: null, notice: null, onRun: noop, onContinue: noop, showDemoContinue: false, onDemoContinue: noop, ...over,
}));

test("A parcel from the page is shown as proposed, not confirmed, with a reason field and a confirm button", () => {
  const html = render(state({ parcelId: PARCEL, parcelConfirmed: false }), { onConfirmParcel: noop, parcelLink: link({ revision: 0, active: null }) });
  assert.match(html, /data-parcel-link="proposed"/);
  assert.match(html, /Proposed parcel \(not confirmed\)/);
  assert.match(html, /Why does this parcel belong to this case\?/);
  assert.match(html, /Confirm this parcel for the case/);
  assert.doesNotMatch(html, /Parcel confirmed for this case/);
});

test("A confirmed parcel shows who confirmed it, when, and why, and no confirm button", () => {
  const html = render(state({ parcelId: PARCEL, parcelConfirmed: true }), { onConfirmParcel: noop, parcelLink: link() });
  assert.match(html, /data-parcel-link="confirmed"/);
  assert.match(html, /Parcel confirmed for this case/);
  assert.ok(html.includes(OFFICER));
  assert.match(html, /2026-12-26 06:34 UTC/);
  assert.match(html, /Reason: Matches the title deed/);
  assert.doesNotMatch(html, /Confirm this parcel for the case/);
});

test("Without a parcel the panel keeps the propose form and shows neither link block", () => {
  const html = render(state(), { onParcelSubmit: noop, onConfirmParcel: noop });
  assert.match(html, /C1 parcel ID for this case/);
  assert.doesNotMatch(html, /data-parcel-link=/);
});

test("The confirm block is absent when the page gives no confirm handler (read-only callers)", () => {
  const html = render(state({ parcelId: PARCEL, parcelConfirmed: false }));
  assert.doesNotMatch(html, /Confirm this parcel for the case/);
});

test("A refusal from C3 and the busy state are shown on the proposed parcel form", () => {
  const html = render(state({ parcelId: PARCEL, parcelConfirmed: false }),
    { onConfirmParcel: noop, confirming: true, confirmError: "The parcel link changed since you loaded it. Reload and try again." });
  assert.match(html, /role="alert"[^>]*>The parcel link changed since you loaded it\. Reload and try again\./);
  assert.match(html, /Confirming…/);
  assert.match(html, /<button[^>]*disabled[^>]*>Confirming…<\/button>/);
});

test("The confirm request carries the last read revision, a trimmed reason and no stale-screening acknowledgement by default", () => {
  assert.deepEqual(confirmParcelLinkBody(PARCEL, "  deed checked  ", link({ revision: 4 })),
    { parcelId: PARCEL, reason: "deed checked", expectedRevision: 4, acknowledgeStaleScreening: false });
  assert.equal(confirmParcelLinkBody(PARCEL, "x", null).expectedRevision, 0);
  assert.equal(confirmParcelLinkBody(PARCEL, "x", null, true).acknowledgeStaleScreening, true);
});

test("The reason must be present and no longer than the server limit", () => {
  assert.ok(parcelLinkReasonProblem("   "));
  assert.equal(parcelLinkReasonProblem("because"), null);
  assert.ok(parcelLinkReasonProblem("x".repeat(PARCEL_LINK_REASON_MAX + 1)));
  assert.equal(parcelLinkReasonProblem("x".repeat(PARCEL_LINK_REASON_MAX)), null);
});

test("The confirmed time is shown in UTC without the browser time zone", () => {
  assert.equal(formatConfirmedAt("2026-12-26T06:34:43.123Z"), "2026-12-26 06:34 UTC");
  assert.equal(formatConfirmedAt("not a date"), "not a date");
});

test("The case page loads the link, sends confirmations to C3 and refreshes screening afterwards", () => {
  const page = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url), "utf8");
  assert.match(page, /getParcelLink\(caseId\)/);
  assert.match(page, /confirmParcelLink\(caseId, confirmParcelLinkBody\(parcelId, reason, parcelLink\)\)/);
  assert.match(page, /onConfirmParcel=\{/);
  assert.match(page, /parcelLink=\{parcelLink\}/);
});

test("The parcel link API calls the C3 endpoint with the officer headers", () => {
  const api = readFileSync(new URL("../../src/modules/workflow-governance/services/parcelLinkApi.ts", import.meta.url), "utf8");
  assert.match(api, /\/api\/workflow-governance\/cases\/\$\{encodeURIComponent\(caseId\)\}\/parcel-link/);
  assert.match(api, /apiPut\(path\(caseId\), body, workflowDevelopmentHeaders\("officer"\), workflowAuthRole\("officer"\)\)/);
});
