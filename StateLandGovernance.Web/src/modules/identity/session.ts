import { IdentityClient, type IdentitySession } from "./identityClient";
import { identityBase, identityMode } from "./identityMode";

export const SESSION_CHANGED_EVENT = "development-session-changed"; // same event the existing session-aware components already listen to

let client: IdentityClient | null = null;

function announce() {
  if (typeof window !== "undefined") window.dispatchEvent(new Event(SESSION_CHANGED_EVENT));
}

/** C4 pages authenticate server-side from an HttpOnly cookie that the existing /api/c4-session route sets from a bearer token. */
async function bridgeToC4(session: IdentitySession) {
  try {
    await fetch("/api/c4-session", { method: "POST", headers: { Authorization: `Bearer ${session.accessToken}` }, cache: "no-store" });
  } catch {
    // C4 pages simply stay unavailable until the next refresh; nothing else depends on this.
  }
}

async function clearC4Bridge() {
  try {
    await fetch("/api/identity-session", { method: "DELETE", cache: "no-store" });
  } catch {
    // The cookie holds a 15-minute token; it dies on its own.
  }
}

export function identityClient(): IdentityClient {
  client ??= new IdentityClient({
    apiBase: identityBase(),
    fetch: (input, init) => globalThis.fetch(input, init),
    now: () => Date.now(),
    setTimer: (fn, ms) => setTimeout(fn, ms),
    clearTimer: (handle) => clearTimeout(handle as ReturnType<typeof setTimeout>),
    onSession: async (session) => { announce(); await bridgeToC4(session); },
    onCleared: async () => { announce(); await clearC4Bridge(); },
  });
  return client;
}

export function currentIdentitySession(): IdentitySession | null {
  if (identityMode() === "legacy" || typeof window === "undefined") return null;
  return identityClient().current();
}

const C3_API_PATH = "/api/workflow-governance/";

/**
 * Used by the shared API client. Legacy: exactly `fetch`. Otherwise C3 calls carry the current identity token and get
 * one refresh + one retry on 401. Other APIs (C1, C4) keep their own tokens and are never rewritten here.
 */
export function identityAwareFetch(url: string, init?: RequestInit): Promise<Response> {
  if (identityMode() === "legacy" || typeof window === "undefined") return fetch(url, init);
  const c = identityClient();
  let path = "";
  try { path = new URL(url, window.location.href).pathname; } catch { /* leave empty */ }
  if (!path.startsWith(C3_API_PATH) || !c.current()) return fetch(url, init);
  return c.fetchWithAuth(url, init);
}

/** Shape of the existing development session, so every existing reader (C3 and C4 components) keeps working unchanged. */
export function identityAsDevelopmentSession() {
  const session = currentIdentitySession();
  if (!session) return null;
  const { accessToken, expiresAtUtc, user } = session;
  return {
    accessToken,
    expiresAtUtc,
    user: {
      username: user.username,
      displayName: user.displayName,
      role: user.role,
      displayRole: user.role,
      institution: user.institution,
      actorId: user.actorId,
      caseId: user.caseId ?? "",
      reference: user.reference ?? "",
      home: user.home,
      permissions: user.permissions,
    },
  };
}
