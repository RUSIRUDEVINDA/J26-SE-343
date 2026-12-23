import { test } from "node:test";
import assert from "node:assert/strict";
import { IdentityClient, lockoutMessage, type IdentityDeps, type IdentitySession } from "../src/modules/identity/identityClient";

const exp = (ms: number, now: number) => new Date(now + ms).toISOString();
const session = (token: string, now: number, life = 15 * 60_000): IdentitySession => ({
  accessToken: token,
  expiresAtUtc: exp(life, now),
  user: { username: "u", displayName: "U", role: "Officer", tokenRole: "Officer", actorId: "a", caseId: "", reference: "", home: "/workflow-governance/cases" },
});
const json = (body: unknown, status = 200, headers: Record<string, string> = {}) =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json", ...headers } });

function harness(handler: (url: string, init: RequestInit) => Response | Promise<Response>) {
  const calls: { url: string; init: RequestInit }[] = [];
  const timers: { fn: () => void; ms: number; cleared: boolean }[] = [];
  const events: string[] = [];
  let now = Date.parse("2026-12-15T10:00:00Z");
  const deps: IdentityDeps = {
    apiBase: "http://api",
    fetch: (async (url: string, init: RequestInit = {}) => { calls.push({ url, init }); return handler(url, init); }) as typeof fetch,
    now: () => now,
    setTimer: (fn, ms) => { const t = { fn, ms, cleared: false }; timers.push(t); return t; },
    clearTimer: (h) => { (h as { cleared: boolean }).cleared = true; },
    onSession: () => { events.push("session"); },
    onCleared: (r) => { events.push("cleared:" + r); },
  };
  return { client: new IdentityClient(deps), calls, timers, events, now: () => now, advance: (ms: number) => { now += ms; } };
}

// Storage must never be touched by the identity store.
for (const name of ["localStorage", "sessionStorage"]) {
  Object.defineProperty(globalThis, name, { configurable: true, get() { throw new Error(`${name} must not be used`); } });
}

test("sign-in keeps the token in memory only and notifies the bridge", async () => {
  const h = harness(() => json(session("tok1", Date.parse("2026-12-15T10:00:00Z"))));
  const r = await h.client.signIn("u", "pw");
  assert.equal(r.ok, true);
  assert.equal(h.client.current()?.accessToken, "tok1");
  assert.deepEqual(h.events, ["session"]);
  assert.equal(h.calls[0].init.credentials, "include");
});

test("wrong password, unknown user and disabled account all show the same message", async () => {
  const h = harness(() => json({ title: "Sign-in failed" }, 401));
  const a = await h.client.signIn("known", "bad");
  const b = await h.client.signIn("nobody", "bad");
  assert.equal(a.ok, false); assert.equal(b.ok, false);
  assert.equal((a as { message: string }).message, "Incorrect username or password.");
  assert.equal((a as { message: string }).message, (b as { message: string }).message);
  assert.equal(h.client.current(), null);
});

test("lockout shows the wait plainly; network failure is 'unavailable', not 'incorrect password'", async () => {
  const locked = await harness(() => json({}, 429, { "Retry-After": "900" })).client.signIn("u", "p");
  assert.equal(locked.ok, false);
  assert.match((locked as { message: string }).message, /Too many failed attempts\. Try again in about 15 minutes\./);
  assert.equal((locked as { kind: string }).kind, "locked");
  const down = await harness(() => { throw new TypeError("network"); }).client.signIn("u", "p");
  assert.equal((down as { kind: string }).kind, "unavailable");
  assert.equal(lockoutMessage(undefined), "Too many failed attempts. Try again later.");
});

test("concurrent refreshes share ONE request, sent with credentials and the CSRF header", async () => {
  let resolve!: (r: Response) => void;
  const gate = new Promise<Response>((r) => { resolve = r; });
  const h = harness(() => gate);
  const all = [h.client.refresh(), h.client.refresh(), h.client.restore(), h.client.refresh()];
  resolve(json(session("fresh", h.now())));
  const results = await Promise.all(all);
  assert.equal(h.calls.length, 1);
  assert.equal(h.calls[0].init.credentials, "include");
  assert.equal((h.calls[0].init.headers as Record<string, string>)["X-Requested-With"], "slg");
  assert.ok(results.every((s) => s?.accessToken === "fresh"));
  await h.client.refresh();
  assert.equal(h.calls.length, 2, "a later refresh is a new request");
});

test("page-load restore with no valid cookie leaves the user signed out", async () => {
  const h = harness(() => json({}, 401));
  assert.equal(await h.client.restore(), null);
  assert.equal(h.client.current(), null);
  assert.deepEqual(h.events, []); // nothing to clear, nothing announced
});

test("a 401 triggers exactly one shared refresh and one retry with the new token", async () => {
  const h = harness((url, init) => {
    if (url.endsWith("/api/identity/sign-in")) return json(session("old", h.now()));
    if (url.endsWith("/api/identity/refresh")) return json(session("new", h.now()));
    const auth = new Headers(init.headers).get("Authorization");
    return auth === "Bearer new" ? json({ ok: true }) : json({}, 401);
  });
  await h.client.signIn("u", "p");
  const responses = await Promise.all([1, 2, 3].map((i) => h.client.fetchWithAuth(`http://api/api/workflow-governance/cases?i=${i}`)));
  assert.deepEqual(responses.map((r) => r.status), [200, 200, 200]);
  assert.equal(h.calls.filter((c) => c.url.endsWith("/api/identity/refresh")).length, 1, "one refresh for three concurrent 401s");
  assert.equal(h.calls.filter((c) => c.url.includes("/cases?")).length, 6, "each request sent twice: original + one retry");
});

test("if the refresh also fails the session is cleared and the 401 is returned (no retry loop)", async () => {
  const h = harness((url) => {
    if (url.endsWith("/api/identity/sign-in")) return json(session("old", h.now()));
    if (url.endsWith("/api/identity/refresh")) return json({}, 401);
    return json({}, 401);
  });
  await h.client.signIn("u", "p");
  const r = await h.client.fetchWithAuth("http://api/api/workflow-governance/cases");
  assert.equal(r.status, 401);
  assert.equal(h.client.current(), null);
  assert.ok(h.events.includes("cleared:expired"));
  assert.equal(h.calls.filter((c) => c.url.includes("/cases")).length, 1, "not retried when nothing could be renewed");
});

test("a retried request that is still 401 ends the session instead of looping", async () => {
  const h = harness((url) => {
    if (url.endsWith("/api/identity/sign-in")) return json(session("a", h.now()));
    if (url.endsWith("/api/identity/refresh")) return json(session("b", h.now()));
    return json({}, 401);
  });
  await h.client.signIn("u", "p");
  const r = await h.client.fetchWithAuth("http://api/x");
  assert.equal(r.status, 401);
  assert.equal(h.calls.filter((c) => c.url === "http://api/x").length, 2);
  assert.equal(h.client.current(), null);
});

test("non-401 responses never cause a refresh", async () => {
  const h = harness((url) => (url.endsWith("/sign-in") ? json(session("a", h.now())) : json({}, 403)));
  await h.client.signIn("u", "p");
  assert.equal((await h.client.fetchWithAuth("http://api/x")).status, 403);
  assert.equal(h.calls.filter((c) => c.url.endsWith("/refresh")).length, 0);
});

test("the refresh timer fires before expiry and a signed-out timer does nothing", async () => {
  const h = harness((url) => json(session(url.endsWith("/sign-in") ? "a" : "b", h.now())));
  await h.client.signIn("u", "p");
  const t = h.timers[h.timers.length - 1];
  assert.equal(t.ms, 15 * 60_000 - 60_000, "renews one minute before the 15-minute token expires");
  t.fn();
  await new Promise((r) => setTimeout(r, 0));
  assert.equal(h.client.current()?.accessToken, "b");
  const stale = h.timers[h.timers.length - 1];
  await h.client.signOut();
  const before = h.calls.length;
  stale.fn();
  await new Promise((r) => setTimeout(r, 0));
  assert.equal(h.calls.length, before, "timer from a cleared session is inert");
});

test("short-lived tokens are renewed at half their remaining life, never in a tight loop", async () => {
  const h = harness(() => json(session("a", h.now(), 30_000)));
  await h.client.signIn("u", "p");
  assert.equal(h.timers[h.timers.length - 1].ms, 15_000);
});

test("sign-out calls the API with the bearer + CSRF header, clears memory and the C4 bridge", async () => {
  const h = harness(() => json(session("a", h.now())));
  await h.client.signIn("u", "p");
  await h.client.signOut();
  const call = h.calls.find((c) => c.url.endsWith("/api/identity/sign-out"))!;
  assert.equal(new Headers(call.init.headers).get("Authorization"), "Bearer a");
  assert.equal(new Headers(call.init.headers).get("X-Requested-With"), "slg");
  assert.equal(h.client.current(), null);
  assert.ok(h.events.includes("cleared:sign-out"));
});

test("sign-out clears local state even if the server call fails", async () => {
  let fail = false;
  const h = harness((url) => { if (fail) throw new TypeError("offline"); return json(session("a", h.now())); });
  await h.client.signIn("u", "p");
  fail = true;
  await h.client.signOut();
  assert.equal(h.client.current(), null);
});

test("a refresh answer that arrives after sign-out cannot bring the session back", async () => {
  let release!: (r: Response) => void;
  const slow = new Promise<Response>((r) => { release = r; });
  const h = harness((url) => (url.endsWith("/sign-in") ? json(session("a", h.now())) : url.endsWith("/refresh") ? slow : json({})));
  await h.client.signIn("u", "p");
  const pending = h.client.refresh();
  await h.client.signOut();
  release(json(session("zombie", h.now())));
  await pending;
  assert.equal(h.client.current(), null);
});

test("change-password surfaces the server's reason and renews the session on success", async () => {
  const h = harness((url) => {
    if (url.endsWith("/sign-in")) return json(session("a", h.now()));
    if (url.endsWith("/change-password")) return json({ detail: "Password must be at least 12 characters." }, 400);
    return json(session("b", h.now()));
  });
  await h.client.signIn("u", "p");
  const bad = await h.client.changePassword("old", "short");
  assert.deepEqual(bad, { ok: false, message: "Password must be at least 12 characters." });

  const h2 = harness((url) => {
    if (url.endsWith("/sign-in")) return json(session("a", h2.now()));
    if (url.endsWith("/change-password")) return new Response(null, { status: 204 });
    return json(session("b", h2.now()));
  });
  await h2.client.signIn("u", "p");
  assert.deepEqual(await h2.client.changePassword("old", "a-long-new-pass"), { ok: true });
  assert.equal(h2.client.current()?.accessToken, "b");
});
