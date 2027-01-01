import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync, existsSync } from "node:fs";
import { canOpenCaseReviewStep, caseReviewSteps, caseReviewStepState, isActiveCaseReviewStep } from "../../src/modules/workflow-governance/services/caseReviewFlow";
import { pp1MockGovernanceScreening } from "../../src/modules/workflow-governance/services/mockGovernanceScreening";

test("DS case review has exactly the five progressive stages", () => {
  assert.deepEqual(caseReviewSteps.map((step) => step.label), [
    "Verify extracted facts",
    "Completeness review",
    "Corrections",
    "Governance screening",
    "Generated workflow",
  ]);
});

test("future steps remain locked until their prerequisites are complete", () => {
  const blocked = { factsComplete: true, completenessComplete: true, correctionsResolved: false, screeningPassed: false };
  assert.equal(canOpenCaseReviewStep("screening", blocked), false);
  assert.equal(canOpenCaseReviewStep("planning", blocked), false);
  assert.equal(caseReviewStepState("screening", "corrections", blocked), "locked");

  const ready = { ...blocked, correctionsResolved: true };
  assert.equal(canOpenCaseReviewStep("screening", ready), true);
  assert.equal(canOpenCaseReviewStep("planning", ready), false);
  assert.equal(canOpenCaseReviewStep("planning", { ...ready, screeningPassed: true }), true);
  assert.equal(caseReviewStepState("facts", "screening", ready), "completed");
});

test("PP1 screening fixture contains only the three passed and verified results", () => {
  assert.deepEqual(pp1MockGovernanceScreening.results.map(result => result.label), [
    "Early governance screening", "Regulatory screening", "Conflict screening",
  ]);
  assert.ok(pp1MockGovernanceScreening.results.every(result => result.status === "Passed" && result.verification === "Verified"));
  assert.equal(pp1MockGovernanceScreening.overallResult, "No issues identified");
  assert.doesNotMatch(JSON.stringify(pp1MockGovernanceScreening), /score|confidence|probability|model|api/i);
});

test("case workspace renders a horizontal stepper and makes no C4 request", () => {
  const source = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url), "utf8");
  const css = readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/CaseDetailPage.module.css", import.meta.url), "utf8");
  assert.match(source, /aria-orientation="horizontal"/);
  assert.match(css, /\.guidedStages\s*\{[\s\S]*?grid-template-columns:repeat\(5/);
  assert.doesNotMatch(source, /GovernanceIntelligence|component-04|\/api\/governance-intelligence/i);
});

test("C3 PP1 bundles and globally applies offline Inter without Google font build dependencies",()=>{
  const css=readFileSync(new URL("../../src/app/globals.css",import.meta.url),"utf8");
  const appHeader=readFileSync(new URL("../../src/shared/components/AppHeader.module.css",import.meta.url),"utf8");
  const layout=readFileSync(new URL("../../src/app/layout.tsx",import.meta.url),"utf8");
  const packageJson=JSON.parse(readFileSync(new URL("../../package.json",import.meta.url),"utf8")) as {dependencies:Record<string,string>};
  const bundledFont=new URL("../../node_modules/@fontsource-variable/inter/files/inter-latin-wght-normal.woff2",import.meta.url);
  const fontCss=readFileSync(new URL("../../node_modules/@fontsource-variable/inter/wght.css",import.meta.url),"utf8");
  assert.ok(packageJson.dependencies["@fontsource-variable/inter"]);
  assert.ok(existsSync(bundledFont));
  assert.match(layout,/@fontsource-variable\/inter\/wght\.css/);
  assert.match(css,/--font-body:\s*"Inter Variable"/);
  assert.match(fontCss,/font-family:\s*'Inter Variable'/);
  assert.match(fontCss,/inter-latin-wght-normal\.woff2/);
  assert.doesNotMatch(`${layout}\n${css}`,/next\/font\/google/);
  assert.doesNotMatch(appHeader,/Times New Roman/);
});

test("investment evidence guidance is local to unresolved investment rows",()=>{
  const source=readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx",import.meta.url),"utf8");
  assert.doesNotMatch(source,/Investment amount\/currency require reviewed source evidence/);
  assert.match(source,/requiresInvestmentReview && <p className=\{styles\.investmentGuidance\}/);
  assert.match(source,/acceptedInvestmentCorrection/);
  assert.match(source,/Applicant correction accepted\./);
});

test("case screen replaces snapshot terminology and removes technical template disclosure",()=>{
  const source=readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx",import.meta.url),"utf8");
  assert.match(source,/Verified Information Saved/);
  assert.doesNotMatch(source,/Snapshot Published|Pending Snapshot|All persisted template findings and configuration sources/);
});

test("screening shows C3's own result through the ScreeningResultPanel, not a fixed checklist",()=>{
  const source=readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx",import.meta.url),"utf8");
  const panel=readFileSync(new URL("../../src/modules/workflow-governance/components/ScreeningResultPanel.tsx",import.meta.url),"utf8");
  assert.match(source,/<ScreeningResultPanel/);
  assert.doesNotMatch(source,/Passed &amp; Verified|Overall Result|screeningResults/);
  assert.match(panel,/Missing inputs/);
  assert.match(panel,/Run screening/);
});

test("correction cards keep response, supporting file, history and status in aligned sections",()=>{
  const source=readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx",import.meta.url),"utf8");
  const css=readFileSync(new URL("../../src/app/workflow-governance/cases/[caseId]/CaseDetailPage.module.css",import.meta.url),"utf8");
  for(const label of ["Applicant response","Supporting file","Requested:","Responded:","StatusBadge"]){assert.ok(source.includes(label),`missing ${label}`);}
  assert.match(css,/\.correctionTitleRow\s*\{[^}]*justify-content:space-between/);
  assert.match(css,/\.correctionFields\s*\{/);
});

test("header auth state offers Sign In or identity with Sign Out and has no expiry display",()=>{
  const header=readFileSync(new URL("../../src/shared/components/AppHeader.tsx",import.meta.url),"utf8");
  const pageLayout=readFileSync(new URL("../../src/shared/components/PageLayout.tsx",import.meta.url),"utf8");
  const sessionBar=readFileSync(new URL("../../src/shared/components/DevelopmentSessionBar.tsx",import.meta.url),"utf8");
  const signIn=readFileSync(new URL("../../src/app/sign-in/page.tsx",import.meta.url),"utf8");
  const signInLink=readFileSync(new URL("../../src/shared/components/SignInLink.tsx",import.meta.url),"utf8");
  // The header's account controls live in the compact session bar.
  assert.match(header,/<DevelopmentSessionBar compact \/>/);
  assert.match(sessionBar,/Sign out/); assert.match(sessionBar,/session\.user\.displayName/); assert.match(sessionBar,/<SignInLink/);
  assert.match(signInLink,/Sign in/);
  assert.doesNotMatch(pageLayout,/<DevelopmentSessionBar/);
  assert.doesNotMatch(sessionBar,/Expires|Development test session/);
  assert.match(signIn,/<h1>Sign in<\/h1>/);
});

test("completeness and corrections never share active state", () => {
  assert.equal(isActiveCaseReviewStep("completeness", "completeness"), true);
  assert.equal(isActiveCaseReviewStep("completeness", "corrections"), false);
  assert.equal(isActiveCaseReviewStep("corrections", "corrections"), true);
  assert.equal(isActiveCaseReviewStep("corrections", "completeness"), false);
});

test("case workspace does not expose a manual proposal selector", () => {
  const source = readFileSync(
    new URL("../../src/app/workflow-governance/cases/[caseId]/page.tsx", import.meta.url),
    "utf8",
  );

  assert.doesNotMatch(source, /selectedProposalId/);
  assert.doesNotMatch(source, /proposal-document-selection/);
});

test("completeness opens the correction package modal and invokes submission", () => {
  const source = readFileSync(
    new URL("../../src/modules/workflow-governance/components/TemplateCompletenessReview.tsx", import.meta.url),
    "utf8",
  );

  assert.match(source, /Send correction package/);
  assert.match(source, /Request applicant corrections/);
  assert.match(source, /Instruction to applicant/);
  assert.match(source, /Additional message to applicant \(optional\)/);
  assert.match(source, /onClick=\{\(\) => void sendPackage\(\)\}/);
});
