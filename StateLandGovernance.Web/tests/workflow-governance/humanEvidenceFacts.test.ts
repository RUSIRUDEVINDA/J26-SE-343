import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { humanEvidenceFactCodes, humanEvidenceFields } from "../../src/modules/workflow-governance/services/humanEvidenceFacts";

const row = (factCode: string, status: string, extra: Record<string, unknown> = {}) =>
  ({ factCode, displayName: `Name of ${factCode}`, status, ...extra });

test("Only the five facts C4 screening or routing needs can be recorded from the PDF", () => {
  assert.deepEqual([...humanEvidenceFactCodes], [
    "investment_amount", "investment_currency", "proposed_land_use", "divisional_secretariat_division", "land_location",
  ]);
});

test("Rows with no machine candidate for those facts are offered", () => {
  const offered = humanEvidenceFields([
    row("investment_amount", "NoCandidate"),
    row("investment_currency", "Unavailable"),
    row("proposed_land_use", "NoCandidate"),
    row("divisional_secretariat_division", "NoCandidate"),
    row("land_location", "Unavailable"),
  ]);
  assert.deepEqual(offered.map((f) => f.factCode), [...humanEvidenceFactCodes]);
});

test("Extracted, confirmed, corrected or rejected rows are never offered", () => {
  for (const status of ["Extracted", "Confirmed", "Corrected", "Rejected", "Unsupported", "Verified", "Ungrounded", "Missing"]) {
    assert.deepEqual(humanEvidenceFields([row("investment_amount", status)]), [], status);
  }
});

test("Facts outside the allowed list are not offered even when they have no candidate", () => {
  assert.deepEqual(humanEvidenceFields([row("applicant_name", "NoCandidate"), row("project_title", "Unavailable"), row("district", "NoCandidate")]), []);
});

test("No value can flow into the form: only code, name and status are copied", () => {
  const [offered] = humanEvidenceFields([row("investment_amount", "NoCandidate", {
    preferredValue: "5000000", candidateValue: "5000000", evidenceQuote: "LKR 5,000,000", pageNumber: 4,
  })]);
  assert.deepEqual(Object.keys(offered).sort(), ["displayName", "factCode", "status"]);
});

test("Empty, null and undefined inventories give an empty list", () => {
  assert.deepEqual(humanEvidenceFields([]), []);
  assert.deepEqual(humanEvidenceFields(null), []);
  assert.deepEqual(humanEvidenceFields(undefined), []);
});

test("The case page mounts the workspace with only the offered rows and pre-fills nothing", () => {
  const page = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url), "utf8");
  assert.match(page, /import \{ HumanEvidenceWorkspace \} from "@\/modules\/workflow-governance\/components\/HumanEvidenceWorkspace"/);
  assert.match(page, /const humanEvidenceCandidates = humanEvidenceFields\(detail\.fieldInventory\)/);
  const mount = page.slice(page.indexOf("<HumanEvidenceWorkspace"), page.indexOf("/>", page.indexOf("<HumanEvidenceWorkspace")) + 2);
  assert.match(mount, /fields=\{humanEvidenceCandidates\}/);
  assert.match(mount, /documentId=\{detail\.proposalSelection\.documentId\}/);
  assert.match(mount, /caseRevision=\{detail\.revision\}/);
  assert.match(mount, /onLinked=\{\(\) => void loadCaseData\(true\)\}/);
  // The workspace takes no value, quote or reason from the page.
  assert.doesNotMatch(mount, /\b(value|defaultValue|quote|reason|initial\w*)=/);
  // It is rendered only when there is something to record and a proposal document to cite.
  assert.match(page, /humanEvidenceCandidates\.length > 0 && detail\.proposalSelection\?\.documentId/);
});

test("The workspace keeps its evidence requirements: page, exact quote, reason and consent", () => {
  const source = readFileSync(new URL("../../src/modules/workflow-governance/components/HumanEvidenceWorkspace.tsx", import.meta.url), "utf8");
  assert.match(source, /const \[value, setValue\] = useState\(""\)/);
  assert.match(source, /const \[quote, setQuote\] = useState\(""\)/);
  assert.match(source, /const \[reason, setReason\] = useState\(""\)/);
  assert.match(source, /disabled=\{!publishConsent \|\| busy[^}]*!value\.trim\(\)[^}]*Number\(page\) < 1[^}]*!quote\.trim\(\)[^}]*!reason\.trim\(\)/);
});
