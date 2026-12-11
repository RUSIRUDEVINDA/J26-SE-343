import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

const read=(path:string)=>fs.readFileSync(new URL(`../../src/${path}`,import.meta.url),"utf8");

test("normal C3 navigation excludes the development OCR demo",()=>{
  const nav=read("shared/constants/navigation.ts");
  const landing=read("app/component-03/page.tsx");
  assert.doesNotMatch(nav,/OCR Intelligence Lab|workflow-governance\/ocr-demo/);
  assert.doesNotMatch(landing,/workflow-governance\/ocr-demo/);
});

test("operational intake and case workspace use governed document analysis",()=>{
  const intake=read("app/workflow-governance/applicant/intake/page.tsx");
  const workspace=read("app/workflow-governance/cases/[caseId]/page.tsx");
  assert.match(intake,/registerCaseIntake/);
  assert.match(workspace,/Governed Documents & Re-analysis Pipeline/);
  assert.match(workspace,/analysisRuns/);
  assert.match(workspace,/17-Field Fact Verification/);
  assert.match(workspace,/ProposalEvidenceViewer/);
  assert.doesNotMatch(workspace,/ocr-demo/);
});

test("operational intake and assignment requests use C3 development authentication",()=>{
  const intake=read("app/workflow-governance/applicant/intake/page.tsx");
  const applications=read("app/workflow-governance/applicant/cases/page.tsx");
  const assignments=read("app/workflow-governance/assignments/page.tsx");
  for(const source of [intake,applications]) {
    assert.match(source,/workflowDevelopmentHeaders\("applicant"\)/);
    assert.match(source,/workflowAuthRole\("applicant"\)/);
  }
  assert.match(assignments,/workflowDevelopmentHeaders\("officer"\)/);
  assert.match(assignments,/workflowAuthRole\("officer"\)/);
});

test("intake file input click does not recurse through the upload zone",()=>{
  const intake=read("app/workflow-governance/applicant/intake/page.tsx");
  assert.match(intake,/onClick=\{\(e\) => e\.stopPropagation\(\)\}/);
  assert.match(intake,/fileInputRef\.current\?\.click\(\)/);
});

test("document classification review uses the C3 local officer authentication path",()=>{
  const completeness=read("modules/workflow-governance/components/CompletenessNextActions.tsx");
  assert.match(completeness,/workflowDevelopmentHeaders\("officer"\)/);
  assert.match(completeness,/workflowAuthRole\("officer"\)/);
  assert.doesNotMatch(completeness,/reason\},undefined,"officer"/);
});

test("OCR demo remains explicitly diagnostic and does not publish governed decisions",()=>{
  const demo=read("modules/workflow-governance/components/OcrDemoPanel.tsx");
  assert.match(demo,/Development OCR Demo/);
  assert.doesNotMatch(demo,/publishSnapshot|generateWorkflowPlan|verifyFact/);
});
