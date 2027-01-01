import assert from "node:assert/strict";
import test, { afterEach } from "node:test";
import { workflowDevelopmentHeaders, workflowAuthRole } from "../../src/modules/workflow-governance/services/workflowDevelopmentHeaders";

const env = process.env as Record<string, string | undefined>;
const priorEnvironment = { node: env.NODE_ENV, optIn: env.NEXT_PUBLIC_WORKFLOW_GOVERNANCE_DEV_AUTH };
const priorWindow = globalThis.window;
afterEach(() => {
  if (priorEnvironment.node === undefined) delete env.NODE_ENV; else env.NODE_ENV = priorEnvironment.node;
  if (priorEnvironment.optIn === undefined) delete env.NEXT_PUBLIC_WORKFLOW_GOVERNANCE_DEV_AUTH; else env.NEXT_PUBLIC_WORKFLOW_GOVERNANCE_DEV_AUTH = priorEnvironment.optIn;
  Object.defineProperty(globalThis, "window", { value: priorWindow, writable: true, configurable: true });
});

function setup(node = "development", hostname = "localhost", optIn = "true") {
  env.NODE_ENV = node; env.NEXT_PUBLIC_WORKFLOW_GOVERNANCE_DEV_AUTH = optIn;
  const session = { accessToken: "TEST-only", expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
    user: { username: "ds", displayName: "Test", role: "Officer", actorId: "33333333-3333-3333-3333-333333333333", caseId: "", reference: "", home: "/" } };
  Object.defineProperty(globalThis, "window", { configurable: true, writable: true, value: {
    location: { hostname }, sessionStorage: { getItem: () => JSON.stringify(session), removeItem: () => undefined },
  } });
}

test("C3 local officer headers require explicit Development opt-in", () => {
  setup();
  const headers = workflowDevelopmentHeaders("officer")?.headers as Record<string, string>;
  assert.equal(headers["X-Actor-Role"], "Officer");
  assert.equal(headers.Authorization, "Bearer TEST-only");
  assert.equal(workflowAuthRole("officer"), "none");
  setup("development", "localhost", "false"); assert.equal(workflowDevelopmentHeaders("officer"), undefined);
});
test("Production never emits C3 development authority headers", () => {
  setup("production"); assert.equal(workflowDevelopmentHeaders("officer"), undefined);
  assert.equal(workflowAuthRole("officer"), "officer");
});
test("A remote hostname cannot use the local Development header scheme", () => {
  setup("development", "example.org"); assert.equal(workflowDevelopmentHeaders("officer"), undefined);
});
test("Applicant headers retain owner identity without officer authority", () => {
  setup();
  const session = { accessToken: "TEST-only", expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
    user: { username: "applicant", displayName: "Applicant", role: "Applicant", actorId: "44444444-4444-4444-4444-444444444444", caseId: "", reference: "", home: "/" } };
  Object.defineProperty(globalThis.window, "sessionStorage", { configurable: true, value: { getItem: () => JSON.stringify(session), removeItem: () => undefined } });
  const headers = workflowDevelopmentHeaders("applicant")?.headers as Record<string, string>;
  assert.equal(headers["X-Actor-Role"], "Applicant");
  assert.equal(headers["X-Actor-Id"], "44444444-4444-4444-4444-444444444444");
  assert.equal(workflowDevelopmentHeaders("none"), undefined);
});

test("C3 development headers require a signed-in role-matching session", () => {
  setup();
  assert.equal(workflowDevelopmentHeaders("applicant"), undefined);
  Object.defineProperty(globalThis.window, "sessionStorage", { configurable: true, value: { getItem: () => null, removeItem: () => undefined } });
  assert.equal(workflowDevelopmentHeaders("officer"), undefined);
});

