import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import {
  documentLabel, documentsPath, dueDateLabel, filterInbox, inboxCounts, inboxPath, ruleLabel, stageHref, valueOrDash, waitingLabel, type InboxItem,
} from "../../src/modules/workflow-governance/services/institutionInbox";

const read = (path: string) => readFileSync(new URL(`../../src/${path}`, import.meta.url), "utf8");
const item = (over: Partial<InboxItem>): InboxItem => ({
  caseId: "11111111-1111-1111-1111-111111111111", caseReference: "LC-2026-001", landUse: "Tourism", extent: "12 acres", district: "Puttalam",
  stageId: "22222222-2222-2222-2222-222222222222", stageCode: "SURVEY_DEPARTMENT", stageName: "Survey Department", institution: "SURVEY_DEPARTMENT",
  status: "Waiting", outcome: null, waitingSinceUtc: "2026-12-22T00:00:00Z", waitingHours: 30, decidedAtUtc: null, ruleIds: [], ...over,
});
const waiting = item({}); const decided = item({ caseReference: "LC-2026-002", status: "Decided", outcome: "Approved", decidedAtUtc: "2026-12-23T00:00:00Z" });

test("The waiting and decided filters split the list, and all keeps everything", () => {
  const rows = [waiting, decided];
  assert.deepEqual(filterInbox(rows, "waiting").map((r) => r.caseReference), ["LC-2026-001"]);
  assert.deepEqual(filterInbox(rows, "decided").map((r) => r.caseReference), ["LC-2026-002"]);
  assert.equal(filterInbox(rows, "all").length, 2);
  assert.deepEqual(inboxCounts(rows), { waiting: 1, decided: 1 });
  assert.deepEqual(filterInbox([], "waiting"), []);
});

test("Filtering never mutates the list it was given", () => {
  const rows = [waiting, decided]; filterInbox(rows, "decided");
  assert.equal(rows.length, 2);
});

test("A row links to the existing institutional request page, so approvals keep using the existing decide action", () => {
  assert.equal(stageHref(waiting), "/workflow-governance/institutional/11111111-1111-1111-1111-111111111111/22222222-2222-2222-2222-222222222222");
  const component = read("modules/workflow-governance/components/InstitutionInbox.tsx");
  assert.match(component, /stageHref\(i\)/);
  assert.doesNotMatch(component, /apiPost|\/decision/, "the inbox must not decide anything itself");
});

test("Waiting time reads in plain words and is never negative", () => {
  assert.equal(waitingLabel(0.2), "under 1 h");
  assert.equal(waitingLabel(5), "5 h");
  assert.equal(waitingLabel(30), "1 day 6 h");
  assert.equal(waitingLabel(48), "2 days");
  assert.equal(waitingLabel(24 * 12 + 5), "12 days");
  assert.equal(waitingLabel(-4), "under 1 h");
});

test("The rules that added a stage are listed, and base stages say so", () => {
  assert.equal(ruleLabel(["TOUR-1", "EXT-2"]), "TOUR-1, EXT-2");
  assert.equal(ruleLabel([]), "Base workflow");
  assert.equal(valueOrDash(null), "—");
  assert.equal(valueOrDash("  "), "—");
  assert.equal(valueOrDash("Puttalam"), "Puttalam");
});

test("Both inbox calls go to the C3 endpoints; the inbox asks for all and filters on the page", () => {
  assert.equal(inboxPath("waiting"), "/api/workflow-governance/cases/institution-inbox?filter=waiting");
  assert.equal(documentsPath, "/api/workflow-governance/cases/institution-documents");
  const component = read("modules/workflow-governance/components/InstitutionInbox.tsx");
  for (const label of ["Waiting", "Decided", "All"]) assert.match(component, new RegExp(`label: "${label}"`));
  for (const column of ["Case", "Land use", "Extent", "District", "Stage", "Status", "Waited", "Added by"]) assert.match(component, new RegExp(`<th>${column}</th>`));
  assert.match(component, /Nothing is waiting for your institution/);
});

test("The inbox page and components do not import from the component-04 folder", () => {
  for (const file of ["app/workflow-governance/inbox/page.tsx", "modules/workflow-governance/components/InstitutionInbox.tsx", "modules/workflow-governance/components/RequiredDocumentsPanel.tsx"])
    assert.doesNotMatch(read(file), /component-04/, file);
  assert.match(read("app/workflow-governance/inbox/page.tsx"), /<InstitutionInbox \/>/);
});

test("A document whose official title is pending says so instead of inventing a name", () => {
  assert.equal(documentLabel({ code: "VALUATION_DOCUMENT", title: "Valuation document", titlePending: true, institution: "VALUATION" }), "Valuation document (official title pending)");
  assert.equal(documentLabel({ code: "SURVEY_PLAN", title: "Survey Plan", titlePending: false, institution: "SURVEY" }), "Survey Plan");
});

test("The stage page shows the documents panel for the institution", () => {
  assert.match(read("modules/workflow-governance/components/WorkflowExecutionWorkspace.tsx"), /<RequiredDocumentsPanel \/>/);
});

test("D11. The due date shows a plain date when derived and 'not set' when the step has no configured days", () => {
  assert.equal(dueDateLabel({ dueDateUtc: "2027-01-12T08:00:00Z" }), "12 Jan 2027");
  assert.equal(dueDateLabel({ dueDateUtc: null }), "not set");
  assert.equal(dueDateLabel({}), "not set");
  assert.equal(dueDateLabel({ dueDateUtc: "garbage" }), "not set");
});

test("D11. The inbox table has lease period, purpose and due date columns, and the due date says how it was derived", () => {
  const source = read("modules/workflow-governance/components/InstitutionInbox.tsx");
  for (const header of ["<th>Lease period</th>", "<th>Purpose</th>", "<th>Due date</th>"]) assert.ok(source.includes(header), header);
  assert.ok(source.includes("valueOrDash(i.leasePeriod)") && source.includes("valueOrDash(i.purpose)"));
  assert.ok(source.includes("title={i.dueDateBasis}") && source.includes("dueDateLabel(i)"));
});
