import assert from "node:assert/strict";
import test from "node:test";
import { buildInput, emptyForm, fromInput, reviewPath } from "../src/modules/component-04/services/caseEvidenceReview";

test("unanswered questions are sent as null, never as no", () => {
  const input = buildInput(emptyForm(), 0);

  assert.equal(input.legalDispute.value, null);
  assert.equal(input.complaints.checked, false);
});

test("a saved review reloads with the same answers and entries", () => {
  const form = emptyForm();
  form.answers.objection = { value: "no", source: "DS objection register" };
  form.lists.complaints = { checked: true, source: "Complaint file", items: [{ complaintId: "C-1", receivedAtUtc: "2026-01-02" }] };

  const reloaded = fromInput(buildInput(form, 2));

  assert.deepEqual(reloaded.answers.objection, form.answers.objection);
  assert.deepEqual(reloaded.lists.complaints, form.lists.complaints);
});

test("without a confirmed link there is no path to save to; with one the path uses that parcel", () => {
  assert.equal(reviewPath("case", { active: null }), null);
  assert.equal(
    reviewPath("case", { active: { parcelId: "parcel", confirmedByActorId: "officer", confirmedAtUtc: "2026-12-28T00:00:00Z" } }),
    "/api/governance-intelligence/cases/case/parcels/parcel/evidence-review");
});
