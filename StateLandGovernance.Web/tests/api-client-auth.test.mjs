import assert from "node:assert/strict";
import test from "node:test";

test("financial requests skip land sessions while land requests retain authentication", async () => {
  const originalFetch = globalThis.fetch;
  const originalWindow = globalThis.window;
  const originalBase = process.env.NEXT_PUBLIC_API_BASE_URL;
  process.env.NEXT_PUBLIC_API_BASE_URL = "http://localhost:5264";
  const { apiGet, apiPost } = await import("../src/lib/apiClient.ts");
  const storage = () => {
    const values = new Map();
    return { getItem: key => values.get(key) ?? null, setItem: (key, value) => values.set(key, value) };
  };
  globalThis.window = { sessionStorage: storage(), localStorage: storage(), location: { hostname: "localhost" } };
  const calls = [];
  globalThis.fetch = async (url, init) => {
    calls.push({ url, init });
    return new Response(JSON.stringify(url.endsWith("/auth/session") ? { accessToken: "test-token" } : { ok: true }));
  };
  try {
    await apiGet("/api/lease-feasibility/documents/limits");
    await apiPost("/api/lease-feasibility/proposals/generate", {});
    assert.equal(calls.length, 2);
    assert.ok(calls.every(call => !call.url.endsWith("/auth/session")));
    await apiGet("/api/v1/land/parcels");
    assert.ok(calls[2].url.endsWith("/api/v1/land/auth/session"));
    assert.equal(calls[3].init.headers.Authorization, "Bearer test-token");
  } finally {
    globalThis.fetch = originalFetch;
    if (originalBase === undefined) delete process.env.NEXT_PUBLIC_API_BASE_URL;
    else process.env.NEXT_PUBLIC_API_BASE_URL = originalBase;
    if (originalWindow === undefined) delete globalThis.window;
    else globalThis.window = originalWindow;
  }
});
