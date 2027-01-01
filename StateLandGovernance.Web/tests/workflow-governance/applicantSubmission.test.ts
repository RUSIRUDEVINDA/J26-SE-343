import assert from "node:assert/strict";
import test from "node:test";
import {
  applicantTrackingHref,
  beginSubmissionOnce,
  submissionProcessingStage,
  submissionStateForAnalysis,
  submissionFocusTarget,
  shouldCloseSubmissionModal,
} from "../../src/modules/workflow-governance/services/applicantSubmission";

test("intake shows one truthful indeterminate stage for the synchronous submission request", () => {
  assert.equal(submissionProcessingStage.label, "Extracting and sending your proposal data");
  assert.match(submissionProcessingStage.description, /reading your proposal/i);
  assert.doesNotMatch(JSON.stringify(submissionProcessingStage), /\b\d{1,3}%\b/);
});

test("only a completed extraction response shows the completed success state", () => {
  assert.equal(submissionStateForAnalysis("Completed"), "success");
  assert.equal(submissionStateForAnalysis("completed"), "success");
  assert.equal(submissionStateForAnalysis("Failed"), "partial");
  assert.equal(submissionStateForAnalysis("Requested"), "partial");
  assert.equal(submissionStateForAnalysis("Running"), "partial");
});

test("View Application uses the returned reference in the applicant tracking route", () => {
  assert.equal(
    applicantTrackingHref("SL-LMS-2026/123 ABC"),
    "/workflow-governance/applicant/tracking/SL-LMS-2026%2F123%20ABC",
  );
});

test("submission lock rejects a second click while the request is active", () => {
  const lock = { current: false };
  assert.equal(beginSubmissionOnce(lock), true);
  assert.equal(beginSubmissionOnce(lock), false);
  lock.current = false;
  assert.equal(beginSubmissionOnce(lock), true);
});

test("only the recoverable error modal can close from Escape", () => {
  assert.equal(shouldCloseSubmissionModal("Escape", "processing"), false);
  assert.equal(shouldCloseSubmissionModal("Escape", "success"), false);
  assert.equal(shouldCloseSubmissionModal("Escape", "partial"), false);
  assert.equal(shouldCloseSubmissionModal("Escape", "error"), true);
  assert.equal(shouldCloseSubmissionModal("Enter", "error"), false);
});

test("keyboard focus stays inside the modal and wraps at both ends", () => {
  assert.equal(submissionFocusTarget(3, -1, false), 0);
  assert.equal(submissionFocusTarget(3, -1, true), 2);
  assert.equal(submissionFocusTarget(3, 0, true), 2);
  assert.equal(submissionFocusTarget(3, 2, false), 0);
  assert.equal(submissionFocusTarget(3, 1, false), null);
  assert.equal(submissionFocusTarget(0, -1, false), null);
});
