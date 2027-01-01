import { test } from "node:test";
import assert from "node:assert/strict";
import { guardDecision, isPublicRoute, requiredRole, safeReturnPath, signInPath } from "../src/modules/identity/guard";
import { parseIdentityMode } from "../src/modules/identity/identityMode";

const officer = { tokenRole: "Officer", home: "/workflow-governance/cases" };
const applicant = { tokenRole: "Applicant", home: "/workflow-governance/applicant/cases" };
const g = (over: Partial<Parameters<typeof guardDecision>[0]>) =>
  guardDecision({ mode: "standard", pathname: "/workflow-governance/cases", restoring: false, user: null, ...over });

test("identity mode defaults to legacy and only accepts the three known values", () => {
  assert.equal(parseIdentityMode(undefined), "legacy");
  assert.equal(parseIdentityMode(""), "legacy");
  assert.equal(parseIdentityMode("STANDARD"), "standard");
  assert.equal(parseIdentityMode(" dual "), "dual");
  assert.equal(parseIdentityMode("production"), "legacy");
});

test("legacy: the guard never intervenes", () => {
  assert.deepEqual(g({ mode: "legacy" }), { action: "allow" });
  assert.deepEqual(g({ mode: "legacy", pathname: "/component-04/assessments" }), { action: "allow" });
});

test("standard: anonymous users are sent to sign-in with a safe returnTo; public routes stay public", () => {
  assert.deepEqual(g({}), { action: "redirect", to: "/sign-in?returnTo=%2Fworkflow-governance%2Fcases" });
  assert.deepEqual(g({ pathname: "/workflow-governance/ocr-demo" }), { action: "redirect", to: "/sign-in?returnTo=%2Fworkflow-governance%2Focr-demo" });
  assert.deepEqual(g({ pathname: "/land-intelligence/parcels" }).action, "redirect");
  assert.equal(g({ pathname: "/sign-in" }).action, "allow");
  assert.equal(g({ pathname: "/" }).action, "allow");
  assert.equal(isPublicRoute("/sign-in/"), true);
  assert.equal(isPublicRoute("/sign-in/anything"), false);
});

test("while the session is being restored a protected page waits instead of redirecting", () => {
  assert.deepEqual(g({ restoring: true }), { action: "wait" });
  assert.equal(g({ restoring: true, pathname: "/sign-in" }).action, "allow");
});

test("role redirect: applicants cannot open officer pages and officers cannot open applicant pages", () => {
  assert.deepEqual(g({ user: applicant, pathname: "/workflow-governance/cases" }), { action: "redirect", to: applicant.home });
  assert.deepEqual(g({ user: applicant, pathname: "/workflow-governance/assignments" }), { action: "redirect", to: applicant.home });
  assert.deepEqual(g({ user: officer, pathname: "/workflow-governance/applicant/intake" }), { action: "redirect", to: officer.home });
  assert.equal(g({ user: applicant, pathname: "/workflow-governance/applicant/intake" }).action, "allow");
  assert.equal(g({ user: officer, pathname: "/workflow-governance/cases/123" }).action, "allow");
  assert.equal(g({ user: officer, pathname: "/workflow-governance/institutional/a/b" }).action, "allow");
  assert.equal(requiredRole("/workflow-governance/applicant"), "Applicant");
  assert.equal(requiredRole("/workflow-governance/applicantx"), "Officer", "prefix match is by path segment");
});

test("the OCR demo page needs a session but any role may open it", () => {
  assert.equal(g({ user: applicant, pathname: "/workflow-governance/ocr-demo" }).action, "allow");
  assert.equal(g({ user: officer, pathname: "/workflow-governance/ocr-demo" }).action, "allow");
  assert.equal(g({ pathname: "/workflow-governance/ocr-demo" }).action, "redirect");
});

test("C4 and other areas need only a session here (C4 admits by role on the server)", () => {
  assert.equal(g({ user: applicant, pathname: "/component-04/assessments" }).action, "allow");
  assert.equal(g({ user: officer, pathname: "/component-04/assessments" }).action, "allow");
  assert.equal(g({ pathname: "/component-04/assessments" }).action, "redirect");
});

test("dual: without an identity session the old development login keeps working", () => {
  assert.deepEqual(g({ mode: "dual" }), { action: "allow" });
  assert.equal(g({ mode: "dual", user: applicant, pathname: "/workflow-governance/cases" }).action, "redirect");
});

test("returnTo only accepts same-site paths", () => {
  assert.equal(safeReturnPath("/workflow-governance/cases"), "/workflow-governance/cases");
  for (const bad of ["//evil.example", "https://evil.example", "javascript:alert(1)", "/\\evil", "/sign-in", "", null, undefined, "workflow-governance"])
    assert.equal(safeReturnPath(bad as string | null | undefined), null, String(bad));
  assert.equal(signInPath("/a", "?x=1"), "/sign-in?returnTo=%2Fa%3Fx%3D1");
  assert.equal(signInPath("//evil"), "/sign-in");
});
