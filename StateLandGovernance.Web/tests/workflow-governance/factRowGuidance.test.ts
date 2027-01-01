import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { factRowGuidance } from "../../src/modules/workflow-governance/services/factRowGuidance";

test("Each server reason code maps to one matching action", () => {
  const cases: Array<[string, string]> = [
    ["ANALYSIS_FAILED", "rerun"],
    ["ANALYSIS_NOT_AVAILABLE", "rerun"],
    ["ANALYSIS_IN_PROGRESS", "wait"],
    ["NO_VALUE_FOUND", "recordFromPdf"],
    ["QUOTE_NOT_MATCHED", "compareWithPdf"],
    ["MACHINE_VALUE_GROUNDED", "verify"],
    ["VERIFIED_IN_SNAPSHOT", "none"],
    ["OFFICER_CONFIRMED", "none"],
    ["OFFICER_CORRECTED", "none"],
    ["OFFICER_UNSUPPORTED", "none"],
    ["OFFICER_REJECTED", "none"],
    ["STATUS_NOT_RECOGNISED", "none"],
  ];
  for (const [reasonCode, action] of cases) {
    assert.equal(factRowGuidance({ reasonCode, reasonText: "Reason." }).action, action, reasonCode);
  }
});

test("The line is the reason followed by the next action, as one short sentence pair", () => {
  assert.equal(
    factRowGuidance({ reasonCode: "NO_VALUE_FOUND", reasonText: "The system found no value for this field.", nextAction: "Find it in the PDF and record it, or ask the applicant." }).line,
    "The system found no value for this field. Find it in the PDF and record it, or ask the applicant.",
  );
  assert.equal(
    factRowGuidance({ reasonCode: "QUOTE_NOT_MATCHED", reasonText: "A value was proposed but its quote could not be matched in the document text.", nextAction: "Compare it with the PDF." }).line,
    "A value was proposed but its quote could not be matched in the document text. Compare it with the PDF.",
  );
});

test("A row with no next action shows only its reason", () => {
  assert.equal(factRowGuidance({ reasonCode: "VERIFIED_IN_SNAPSHOT", reasonText: "Saved in the verified facts.", nextAction: null }).line, "Saved in the verified facts.");
  assert.equal(factRowGuidance({ reasonCode: "OFFICER_CONFIRMED", reasonText: "Confirmed by an officer.", nextAction: "   " }).line, "Confirmed by an officer.");
});

test("A server that sends no reason (older API, demo rows) shows nothing and offers no extra action", () => {
  assert.deepEqual(factRowGuidance({}), { line: null, action: "none" });
  assert.deepEqual(factRowGuidance({ reasonCode: "NO_VALUE_FOUND", reasonText: null }), { line: null, action: "none" });
  assert.deepEqual(factRowGuidance({ reasonCode: "NO_VALUE_FOUND", reasonText: "  " }), { line: null, action: "none" });
});

test("An unknown reason code is shown but gets no button", () => {
  assert.deepEqual(factRowGuidance({ reasonCode: "SOMETHING_NEW", reasonText: "New reason." }), { line: "New reason.", action: "none" });
  assert.equal(factRowGuidance({ reasonCode: "constructor", reasonText: "x" }).action, "none");
  assert.equal(factRowGuidance({ reasonCode: "__proto__", reasonText: "x" }).action, "none");
});

test("The Verify list shows the server's line and the matching buttons", () => {
  const page = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url), "utf8");
  assert.match(page, /import \{ factRowGuidance \} from "@\/modules\/workflow-governance\/services\/factRowGuidance"/);
  assert.match(page, /const guidance = factRowGuidance\(row\)/);
  assert.match(page, /\{guidance\.line && <p className=\{styles\.rowReason\}>\{guidance\.line\}<\/p>\}/);
  assert.match(page, /guidance\.action === "compareWithPdf" \? "Compare with PDF" : "Open PDF"/);
  assert.match(page, /guidance\.action === "rerun" && selectedProposalDocument\(detail\)/);
  assert.match(page, /Re-run analysis/);
  assert.match(page, /guidance\.action === "recordFromPdf" && humanEvidenceCandidates\.some\(field => field\.factCode === row\.factCode\)/);
  assert.match(page, /id="human-evidence-workspace"/);
  // The existing investment guidance and clarification actions are kept.
  assert.match(page, /requiresInvestmentReview && <p className=\{styles\.investmentGuidance\}/);
  assert.match(page, /Request clarification/);
  const css = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/CaseDetailPage.module.css", import.meta.url), "utf8");
  assert.match(css, /\.rowReason\s*\{/);
});

test("The row type carries the three server fields", () => {
  const types = readFileSync(new URL("../../src/modules/workflow-governance/types/caseManagement.ts", import.meta.url), "utf8");
  assert.match(types, /reasonCode\?: string \| null;/);
  assert.match(types, /reasonText\?: string \| null;/);
  assert.match(types, /nextAction\?: string \| null;/);
});

test("Retry Analysis sends the same mixed language mode as the intake form", () => {
  const page = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url), "utf8");
  const call = page.slice(page.indexOf("await reanalyzeDocument("), page.indexOf(");", page.indexOf("await reanalyzeDocument(")));
  assert.match(call, /languageMode: "sin\+eng"/);
  assert.match(call, /semanticProvider: "gemini"/);

  const api = readFileSync(new URL("../../src/modules/workflow-governance/services/workflowGovernanceApi.ts", import.meta.url), "utf8");
  assert.match(api, /languageMode\?: string/);
  assert.match(api, /query\.set\("languageMode", options\.languageMode\)/);

  const intake = readFileSync(new URL("../../src/app/workflow-governance/applicant/intake/page.tsx", import.meta.url), "utf8");
  assert.match(intake, /useState<string>\("sin\+eng"\)/);
});
