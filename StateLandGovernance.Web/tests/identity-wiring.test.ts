import { test, beforeEach, afterEach } from "node:test";
import assert from "node:assert/strict";

type Call = { url: string; method: string; auth: string | null };
let calls: Call[] = [];
const saved = { fetch: globalThis.fetch, window: (globalThis as { window?: unknown }).window, mode: process.env.NEXT_PUBLIC_IDENTITY_MODE };

const user = { username: "ds", displayName: "DS Officer", role: "DS Officer", tokenRole: "Officer", institution: "DS", actorId: "44fe5f4d-c935-531d-9097-2f1a14bdada8", caseId: "", reference: "", home: "/workflow-governance/cases" };
const applicantUser = { ...user, username: "ap", displayName: "Applicant", role: "Applicant", tokenRole: "Applicant", institution: undefined, home: "/workflow-governance/applicant/cases" };

function install(signInUser: typeof user) {
  calls = [];
  (globalThis as { window?: unknown }).window = {
    dispatchEvent() { return true; },
    location: { href: "http://localhost:3001/", hostname: "localhost" },
  };
  globalThis.fetch = (async (url: string, init: RequestInit = {}) => {
    calls.push({ url: String(url), method: init.method ?? "GET", auth: new Headers(init.headers).get("Authorization") });
    if (String(url).endsWith("/api/identity/sign-in")) return Response.json({ accessToken: "TOKEN", expiresAtUtc: new Date(Date.now() + 900_000).toISOString(), user: signInUser });
    if (String(url).endsWith("/api/identity/sign-out")) return new Response(null, { status: 204 });
    return new Response(null, { status: 200 });
  }) as typeof fetch;
}

beforeEach(() => { process.env.NEXT_PUBLIC_IDENTITY_MODE = "standard"; });
afterEach(() => {
  globalThis.fetch = saved.fetch;
  (globalThis as { window?: unknown }).window = saved.window;
  if (saved.mode === undefined) delete process.env.NEXT_PUBLIC_IDENTITY_MODE; else process.env.NEXT_PUBLIC_IDENTITY_MODE = saved.mode;
});

async function modules() {
  const session = await import("../src/modules/identity/session");
  const dev = await import("../src/lib/developmentSession");
  const headers = await import("../src/modules/workflow-governance/services/workflowDevelopmentHeaders");
  return { session, dev, headers };
}

test("standard: existing session readers (C3 and C4) see the identity session; C3 headers are Bearer only", async () => {
  install(user);
  const { session, dev, headers } = await modules();
  assert.equal(dev.readDevelopmentSession(), null, "no session before sign-in, and sessionStorage is not consulted");
  const result = await session.identityClient().signIn("ds", "pw");
  assert.equal(result.ok, true);

  const seen = dev.readDevelopmentSession()!;
  assert.equal(seen.accessToken, "TOKEN");
  assert.equal(seen.user.actorId, user.actorId);
  assert.equal(seen.user.institution, "DS");
  assert.equal(seen.user.home, "/workflow-governance/cases");

  const h = headers.workflowDevelopmentHeaders("officer")!;
  assert.deepEqual(h.headers, { Authorization: "Bearer TOKEN" }, "no X-Actor-* headers in identity mode");
  assert.equal(headers.workflowDevelopmentHeaders("applicant"), undefined, "an officer session is not offered as an applicant");
  assert.equal(headers.workflowAuthRole("officer"), "none", "standard never mints C1 demo tokens");
  assert.equal(headers.workflowAuthRole("applicant"), "none");
  await session.identityClient().signOut();
});

test("standard: applicant session yields applicant headers only", async () => {
  install(applicantUser as unknown as typeof user);
  const { session, headers } = await modules();
  await session.identityClient().signIn("ap", "pw");
  assert.deepEqual(headers.workflowDevelopmentHeaders("applicant")!.headers, { Authorization: "Bearer TOKEN" });
  assert.equal(headers.workflowDevelopmentHeaders("officer"), undefined);
  await session.identityClient().signOut();
});

test("sign-in re-posts the token to /api/c4-session; sign-out clears the C4 cookie route and the session", async () => {
  install(user);
  const { session, dev } = await modules();
  await session.identityClient().signIn("ds", "pw");
  const bridge = calls.find((c) => c.url === "/api/c4-session");
  assert.ok(bridge, "C4 bridge was called after sign-in");
  assert.equal(bridge!.method, "POST");
  assert.equal(bridge!.auth, "Bearer TOKEN");
  await session.identityClient().signOut();
  assert.ok(calls.some((c) => c.url === "/api/identity-session" && c.method === "DELETE"));
  assert.equal(dev.readDevelopmentSession(), null);
});

test("shared fetch only rewrites C3 API calls; C1/C4 requests keep their own credentials", async () => {
  install(user);
  const { session } = await modules();
  await session.identityClient().signIn("ds", "pw");
  calls.length = 0;
  await session.identityAwareFetch("http://localhost:5265/api/workflow-governance/cases", { headers: { Authorization: "Bearer stale" } });
  await session.identityAwareFetch("http://localhost:5265/api/v1/land/parcels", { headers: { Authorization: "Bearer c1-own" } });
  assert.equal(calls[0].auth, "Bearer TOKEN", "stale C3 token replaced with the current identity token");
  assert.equal(calls[1].auth, "Bearer c1-own", "non-C3 call untouched");
  await session.identityClient().signOut();
});

test("legacy: nothing changes (no identity reads, original header rules, plain fetch)", async () => {
  process.env.NEXT_PUBLIC_IDENTITY_MODE = "legacy";
  install(user);
  const { session, dev, headers } = await modules();
  assert.equal(session.currentIdentitySession(), null);
  assert.equal(dev.readDevelopmentSession(), null);
  assert.equal(headers.workflowDevelopmentHeaders("officer"), undefined, "DEV_AUTH flag is off, so no headers - exactly as before");
  assert.equal(headers.workflowAuthRole("officer"), "officer");
  await session.identityAwareFetch("http://localhost:5264/api/workflow-governance/cases", { headers: { Authorization: "Bearer keep" } });
  assert.equal(calls[0].auth, "Bearer keep");
  assert.equal(calls.length, 1);
});
