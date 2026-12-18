import assert from "node:assert/strict";
import test from "node:test";
import React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { ApplicantSubmissionModal } from "../../src/app/workflow-governance/applicant/intake/ApplicantSubmissionModal";
import type { RegisterCaseIntakeResponse } from "../../src/modules/workflow-governance/types/caseManagement";

const result: RegisterCaseIntakeResponse = {
  leaseCaseId: "internal-guid-must-not-display",
  applicationReference: "SL-LMS-2026-123456",
  status: "Draft",
  governedDocumentId: "document-guid-must-not-display",
  documentVersionId: "version-guid-must-not-display",
  documentAnalysisId: "analysis-guid-must-not-display",
  analysisRunId: "run-guid-must-not-display",
  analysisExecutionStatus: "Completed",
  extractedCandidatesCount: 17,
};

function render(state: "processing" | "success" | "partial" | "error", value: RegisterCaseIntakeResponse | null = result) {
  return renderToStaticMarkup(React.createElement(ApplicantSubmissionModal, {
    state,
    result: value,
    onTryAgain: () => undefined,
    onClose: () => undefined,
  }));
}

test("processing modal explains the wait and exposes one real indeterminate stage", () => {
  const html = render("processing", null);
  assert.match(html, /role="dialog"/);
  assert.match(html, /Processing your proposal/);
  assert.match(html, /extracting information from your document and preparing your application/i);
  assert.match(html, /This may take about a minute/);
  assert.match(html, /Please keep this window open/);
  assert.match(html, /Extracting and sending your proposal data/);
  assert.doesNotMatch(html, /\b\d{1,3}%\b/);
  assert.doesNotMatch(html, /Gemini|OCR engine|background worker|JSON|document intelligence/i);
});

test("success modal shows the public reference and both applicant choices without internal identifiers", () => {
  const html = render("success");
  assert.match(html, /Application submitted successfully/);
  assert.match(html, /Your proposal has been processed and your application is ready to track/);
  assert.match(html, /SL-LMS-2026-123456/);
  assert.match(html, /View Application/);
  assert.match(html, /Back to My Applications/);
  assert.doesNotMatch(html, /internal-guid|document-guid|analysis-guid|version-guid|run-guid/);
  assert.match(html, /applicant\/tracking\/SL-LMS-2026-123456/);
});

test("partial pipeline failure tells the applicant the saved application should not be resubmitted", () => {
  const html = render("partial", { ...result, analysisExecutionStatus: "Failed" });
  assert.match(html, /Your application was received/);
  assert.match(html, /Please don’t submit it again/);
  assert.match(html, /View Application/);
  assert.doesNotMatch(html, /Try Again/);
});

test("submission errors show safe retry and close actions without raw server data", () => {
  const html = render("error", null);
  assert.match(html, /We couldn’t submit your application/);
  assert.match(html, /Try Again/);
  assert.match(html, />Close</);
  assert.doesNotMatch(html, /stack trace|HTTP 500|database exception|\{.*error.*\}/i);
});
