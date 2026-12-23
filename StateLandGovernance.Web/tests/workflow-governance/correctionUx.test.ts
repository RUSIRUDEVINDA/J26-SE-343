import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { applicantCorrectionStatus, applicantFacingInstruction, correctionPackageStatus, suggestedApplicantInstruction } from "../../src/modules/workflow-governance/services/correctionUx";

test("correction instructions use short applicant-facing English", () => {
  assert.equal(suggestedApplicantInstruction("Project land location"), "Please confirm the exact location of the proposed land.");
  assert.match(suggestedApplicantInstruction("Raw material costs or explicit inapplicability explanation"), /^Please provide/);
  assert.doesNotMatch(suggestedApplicantInstruction("Project land location"), /grounding|confidence|evaluator/i);
  assert.equal(applicantFacingInstruction("Project land location", "Evidence quote failed exact page grounding."), "Please confirm the exact location of the proposed land.");
  assert.equal(applicantFacingInstruction("Project land location", "Please confirm the exact location."), "Please confirm the exact location.");
});

test("item and package statuses describe independent progress", () => {
  assert.equal(applicantCorrectionStatus("Pending"), "Action Required");
  assert.equal(applicantCorrectionStatus("ChangesRequested"), "More information required");
  assert.equal(applicantCorrectionStatus("AcceptedAwaitingReassessment"), "Accepted");
  assert.equal(correctionPackageStatus([{ status: "SubmittedAwaitingReview" }, { status: "Pending" }]), "Partially Submitted");
  assert.equal(correctionPackageStatus([{ status: "AcceptedAwaitingReassessment" }, { status: "Pending" }]), "Partially Resolved");
  assert.equal(correctionPackageStatus([{ status: "AcceptedAwaitingReassessment" }, { status: "AcceptedAwaitingReassessment" }]), "Resolved");
});

test("normal DS correction UI has no standalone document-classification request", () => {
  const source = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url), "utf8");
  assert.doesNotMatch(source, /Document Classification Code|Dispatch Correction Notice|Request Applicant Correction|showCorrectionModal/);
  assert.match(source, /No correction requests are recorded for this case/);
});

test("applicant correction UI has independent response controls per item", () => {
  const source = readFileSync(new URL("../../src/app/workflow-governance/applicant/tracking/[reference]/page.tsx", import.meta.url), "utf8");
  assert.match(source, /tracking\.correctionNotices\.map/);
  assert.match(source, /responseNotes\[notice\.requestId\]/);
  assert.match(source, /responseFiles\[notice\.requestId\]/);
  assert.match(source, /Submit this response/);
  assert.match(source, /Please enter a response, attach a file, or both/);
  assert.doesNotMatch(source, /Combined correction request|handleRespondToBatch|respondToCorrectionBatch/);
});
