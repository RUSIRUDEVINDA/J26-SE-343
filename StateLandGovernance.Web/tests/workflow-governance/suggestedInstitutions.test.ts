import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import {
  addDepartmentBody, dismissedStorageKey, dismissSuggestion, readDismissed, suggestionReason, suggestionsPath, visibleSuggestions, writeDismissed,
  institutionLabel, type PlanSuggestion, addInstitutionBody, addInstitutionPath, additionLabel, canSubmitAddition, planAdditionReason,
  EXECUTION_ADDITION_MESSAGE,
} from "../../src/modules/workflow-governance/services/suggestedInstitutions";

const coast: PlanSuggestion = { institution: "COAST_CONSERVATION_DEPARTMENT", ruleIds: ["SUG-TOURISM-COAST"], reason: "Tourism land near the coast usually needs Coast Conservation approval." };
const boi: PlanSuggestion = { institution: "BOARD_OF_INVESTMENT", ruleIds: ["SUG-BOI-INVESTMENT", "SUG-COMPANY-BOI"], reason: "A big investment." };
const read = (path: string) => readFileSync(new URL(`../../src/modules/workflow-governance/${path}`, import.meta.url), "utf8");

test("The reason recorded with an added department names the rule", () => {
  assert.equal(suggestionReason(coast), "Suggested by rule SUG-TOURISM-COAST: Tourism land near the coast usually needs Coast Conservation approval.");
  assert.match(suggestionReason(boi), /^Suggested by rule SUG-BOI-INVESTMENT, SUG-COMPANY-BOI: /);
});

test("A very long reason is shortened, never dropped", () => {
  const long = suggestionReason({ ...coast, reason: "x".repeat(2000) });
  assert.ok(long.length <= 480);
  assert.match(long, /^Suggested by rule SUG-TOURISM-COAST: x+…$/);
});

test("Adding a suggestion sends exactly the body the existing add-department action expects", () => {
  assert.deepEqual(addDepartmentBody(coast, 4, 7), {
    expectedExecutionRevision: 4, expectedCaseRevision: 7, institution: "COAST_CONSERVATION_DEPARTMENT", reason: suggestionReason(coast),
  });
});

test("Dismissed suggestions are hidden, others stay, and an unknown list shows everything", () => {
  const dismissed = dismissSuggestion([], "BOARD_OF_INVESTMENT", new Date("2026-12-23T10:00:00Z"));
  assert.deepEqual(dismissed, [{ institution: "BOARD_OF_INVESTMENT", at: "2026-12-23T10:00:00.000Z" }]);
  assert.deepEqual(visibleSuggestions([coast, boi], dismissed).map(s => s.institution), ["COAST_CONSERVATION_DEPARTMENT"]);
  assert.equal(visibleSuggestions([coast, boi], []).length, 2);
  assert.deepEqual(visibleSuggestions(undefined, dismissed), []);
  assert.equal(dismissSuggestion(dismissed, "BOARD_OF_INVESTMENT", new Date()).length, 1);
});

test("Dismissals are kept per case in browser storage and survive a bad value", () => {
  const store = new Map<string, string>();
  const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => void store.set(k, v) };
  writeDismissed(storage, "case-1", dismissSuggestion([], "BOARD_OF_INVESTMENT", new Date("2026-12-23T10:00:00Z")));
  assert.equal(readDismissed(storage, "case-1").length, 1);
  assert.equal(readDismissed(storage, "case-2").length, 0);
  store.set(dismissedStorageKey("case-3"), "{not json");
  assert.deepEqual(readDismissed(storage, "case-3"), []);
  assert.deepEqual(readDismissed(undefined, "case-1"), []);
});

test("Names read plainly and unknown codes fall back to readable text", () => {
  assert.equal(institutionLabel("COAST_CONSERVATION_DEPARTMENT"), "Coast Conservation Department");
  assert.equal(institutionLabel("STATE_PLANTATION_BODIES"), "State Plantation Bodies");
});

test("The DS workspace loads suggestions and adds through the existing department action only", () => {
  const source = read("components/WorkflowExecutionWorkspace.tsx");
  assert.match(source, /suggestionsPath\(caseId\)/);
  assert.match(source, /\/workflow-execution\/departments`, addDepartmentBody\(suggestion, state\.revision, state\.caseRevision\)/);
  assert.match(source, /state\.institution === "DS" && <SuggestedInstitutions[^>]*canAdd/);
  assert.equal(suggestionsPath("abc"), "/api/workflow-governance/cases/abc/workflow-execution/suggestions");
});

test("The plan workspace lets the DS add a suggestion before approval, through the plan endpoint and never the execution action", () => {
  const source = read("components/WorkflowPlanWorkspace.tsx");
  assert.match(source, /<SuggestedInstitutions[^>]*canAdd=\{state\.addition\?\.allowed === true\}/);
  assert.match(source, /onAdd=\{suggestion => addInstitution\(suggestion\.institution, planAdditionReason\(suggestion\), suggestion\.ruleIds\)\}/);
  assert.match(source, /apiPost<State>\(addInstitutionPath\(caseId\), addInstitutionBody\(state, institution, why, ruleIds\)/);
  assert.doesNotMatch(source, /workflow-execution\/departments/);
});

test("The plan workspace offers a dropdown of the remaining pool with a required reason, only while adding is allowed", () => {
  const source = read("components/WorkflowPlanWorkspace.tsx");
  assert.match(source, /state\.addition\?\.allowed && state\.addableInstitutions && state\.addableInstitutions\.length > 0/);
  assert.match(source, /state\.addableInstitutions\.map\(code => <option key=\{code\} value=\{code\}>/);
  assert.match(source, /disabled=\{busy \|\| !canSubmitAddition\(pick, pickReason\)\}/);
  assert.match(source, /data-testid="plan-addition-status">\{state\.addition\.message\}/);   // the plain reason adding is or is not possible
});

test("The plan add request carries the displayed revisions, the institution, the trimmed reason and the rule ids", () => {
  const body = addInstitutionBody({ snapshotId: "snap", caseRevision: 7, activePlan: { id: "plan", revision: 2 } }, "BOARD_OF_INVESTMENT", "  Large investment.  ", ["SUG-BOI-INVESTMENT"]);
  assert.deepEqual(body, { verifiedFactSnapshotId: "snap", expectedCaseRevision: 7, expectedPlanId: "plan", expectedPlanRevision: 2,
    institution: "BOARD_OF_INVESTMENT", reason: "Large investment.", ruleIds: ["SUG-BOI-INVESTMENT"] });
  assert.equal(addInstitutionBody({ caseRevision: 1 }, "X", "y").ruleIds.length, 0);
  assert.equal(addInstitutionPath("a b"), "/api/workflow-governance/cases/a%20b/workflow-plan/add-institution");
});

test("A plan addition needs an institution and a reason; a suggestion's reason names the rule and fits the server limit", () => {
  assert.equal(canSubmitAddition("", "reason"), false);
  assert.equal(canSubmitAddition("BOARD_OF_INVESTMENT", "   "), false);
  assert.equal(canSubmitAddition("BOARD_OF_INVESTMENT", "reason"), true);
  assert.match(planAdditionReason(coast), /^Suggested by rule SUG-TOURISM-COAST: /);
  const long = planAdditionReason({ ...coast, reason: "x".repeat(900) });
  assert.ok(long.length <= 400 && long.endsWith("…"));
});

test("An institution the DS added is labelled 'Added by DS: <reason>' in the plan; rule-added ones are not", () => {
  assert.equal(additionLabel("Added by DS: Needs the water authority view."), "Added by DS: Needs the water authority view.");
  assert.equal(additionLabel("Added by rule X: Tourism."), null);
  assert.equal(additionLabel("Added by DS:   "), null);
  const source = read("components/WorkflowPlanWorkspace.tsx");
  assert.match(source, /additionLabel\(stage\.explanation\) \?\? simpleEvidence\(stage,resolvedDs\)/);
});

test("The execution workspace tells the DS plainly when its add action applies and when it stops", () => {
  assert.match(EXECUTION_ADDITION_MESSAGE, /after the DS decision and before the Survey or provincial stage starts/);
  assert.match(EXECUTION_ADDITION_MESSAGE, /plan page/);
  assert.match(read("components/WorkflowExecutionWorkspace.tsx"), /data-testid="execution-addition-note">\{EXECUTION_ADDITION_MESSAGE\}/);
});

test("The suggestions component offers Add only when allowed, always offers Dismiss, and says dismissal is not recorded", () => {
  const source = read("components/SuggestedInstitutions.tsx");
  assert.match(source, /canAdd && onAdd && <Button[\s\S]*?>Add to workflow<\/Button>/);
  assert.match(source, />Dismiss<\/Button>/);
  assert.match(source, /not recorded on the server/);
  assert.match(source, /if \(visible\.length === 0\) return null/);
});

test("A failing suggestions request is swallowed so the DS page keeps working", () => {
  const source = read("components/WorkflowExecutionWorkspace.tsx");
  assert.match(source, /\.catch\(\(\) => \{ if \(live\) setSuggestions\(\[\]\); \}\)/);
});
