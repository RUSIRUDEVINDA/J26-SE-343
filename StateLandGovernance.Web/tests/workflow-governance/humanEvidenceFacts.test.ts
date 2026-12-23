import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import {
  humanEvidenceFactCodes,
  humanEvidenceFields,
  humanEvidenceValueKind,
  humanEvidenceValueKinds,
} from "../../src/modules/workflow-governance/services/humanEvidenceFacts";

const row = (factCode: string, status: string, extra: Record<string, unknown> = {}) =>
  ({ factCode, displayName: `Name of ${factCode}`, status, ...extra });

const canonicalSeventeen = [
  "applicant_name", "applicant_type", "project_title", "project_purpose", "land_location", "district",
  "divisional_secretariat_division", "land_extent", "land_extent_unit", "requested_lease_period",
  "proposed_land_use", "investment_amount", "investment_currency", "expected_employment",
  "project_description", "supporting_document_references", "legal_statutory_basis",
];

test("All 17 canonical proposal facts can be recorded from the PDF", () => {
  assert.deepEqual([...humanEvidenceFactCodes], canonicalSeventeen);
});

test("The offered list matches the server's canonical 17 and the extractor's catalogue", () => {
  const controller = readFileSync(new URL("../../../StateLandGovernance/src/Modules/WorkflowGovernance/Presentation/Controllers/CasesController.cs", import.meta.url), "utf8");
  const block = controller.slice(controller.indexOf("Canonical17Fields"), controller.indexOf("};", controller.indexOf("Canonical17Fields")));
  const serverCodes = [...block.matchAll(/\("([a-z_]+)",\s*"[^"]+"\)/g)].map((match) => match[1]);
  assert.deepEqual(serverCodes, canonicalSeventeen);
  assert.deepEqual([...humanEvidenceFactCodes], serverCodes);

  const catalogue = readFileSync(new URL("../../../StateLandGovernance/src/Modules/WorkflowGovernance/document-intelligence-service/app/semantic/catalog.py", import.meta.url), "utf8");
  const kinds = [...catalogue.matchAll(/value_kind="([A-Za-z]+)"/g)].map((match) => match[1]);
  assert.equal(kinds.length, 17);
  // A human-recorded value uses the same kind the extractor gives that fact.
  assert.deepEqual(Object.values(humanEvidenceValueKinds), kinds);
});

test("Every fact has a value kind chosen per field, and unknown facts have none", () => {
  for (const code of canonicalSeventeen) assert.equal(humanEvidenceValueKind(code), "Text", code);
  assert.equal(humanEvidenceValueKind("made_up_fact"), undefined);
  assert.equal(humanEvidenceValueKind("constructor"), undefined);
  assert.equal(humanEvidenceValueKind("__proto__"), undefined);
});

test("Rows with no machine candidate are offered for every one of the 17 facts", () => {
  const offered = humanEvidenceFields(canonicalSeventeen.map((code, index) => row(code, index % 2 ? "Unavailable" : "NoCandidate")));
  assert.deepEqual(offered.map((f) => f.factCode), canonicalSeventeen);
  assert.ok(offered.every((f) => f.valueKind === "Text"));
});

test("Extracted, confirmed, corrected or rejected rows are never offered", () => {
  for (const code of canonicalSeventeen) {
    for (const status of ["Extracted", "Confirmed", "Corrected", "Rejected", "Unsupported", "Verified", "Ungrounded", "Missing"]) {
      assert.deepEqual(humanEvidenceFields([row(code, status)]), [], `${code} ${status}`);
    }
  }
});

test("Facts outside the canonical 17 are not offered even when they have no candidate", () => {
  assert.deepEqual(humanEvidenceFields([row("made_up_fact", "NoCandidate"), row("lease_rent", "Unavailable"), row("constructor", "NoCandidate")]), []);
});

test("No value can flow into the form: only code, name, status and the default value type are copied", () => {
  const [offered] = humanEvidenceFields([row("investment_amount", "NoCandidate", {
    preferredValue: "5000000", candidateValue: "5000000", evidenceQuote: "LKR 5,000,000", pageNumber: 4, valueKind: "Decimal",
  })]);
  assert.deepEqual(Object.keys(offered).sort(), ["displayName", "factCode", "status", "valueKind"]);
  // The value type comes from the table, never from the row that was passed in.
  assert.equal(offered.valueKind, "Text");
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

test("The workspace starts from the fact's default value type and keeps its evidence requirements", () => {
  const source = readFileSync(new URL("../../src/modules/workflow-governance/components/HumanEvidenceWorkspace.tsx", import.meta.url), "utf8");
  assert.match(source, /const \[value, setValue\] = useState\(""\)/);
  assert.match(source, /const \[quote, setQuote\] = useState\(""\)/);
  assert.match(source, /const \[reason, setReason\] = useState\(""\)/);
  assert.match(source, /setKind\(candidates\.find\(field => field\.factCode === event\.target\.value\)\?\.valueKind \?\? "Text"\)/);
  assert.match(source, /disabled=\{!publishConsent \|\| busy[^}]*!value\.trim\(\)[^}]*Number\(page\) < 1[^}]*!quote\.trim\(\)[^}]*!reason\.trim\(\)/);
});
