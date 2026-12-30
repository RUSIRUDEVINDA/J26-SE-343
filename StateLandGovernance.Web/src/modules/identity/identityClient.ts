// In-memory identity session. The access token is NEVER written to localStorage/sessionStorage/cookies by this module.
// The refresh token lives only in the API's HttpOnly cookie; this code cannot read it.

export type IdentityUser = {
  username: string;
  displayName: string;
  role: string;
  tokenRole: string;
  institution?: string;
  actorId: string;
  caseId: string;
  reference: string;
  home: string;
  mustChangePassword?: boolean;
  email?: string;
  emailConfirmed?: boolean;
  permissions?: string[];
};

export type IdentitySession = { accessToken: string; expiresAtUtc: string; user: IdentityUser };

export type SignInResult =
  | { ok: true; session: IdentitySession }
  | { ok: false; kind: "invalid" | "locked" | "unavailable"; message: string; retryAfterSeconds?: number };

export type ChangePasswordResult = { ok: true } | { ok: false; message: string };

export type IdentityDeps = {
  apiBase: string;
  fetch: typeof fetch;
  now: () => number;
  setTimer: (fn: () => void, ms: number) => unknown;
  clearTimer: (handle: unknown) => void;
  /** Called after every successful sign-in or refresh with the new session. */
  onSession?: (session: IdentitySession) => void | Promise<void>;
  /** Called after the session is gone (sign-out, failed refresh, expired). */
  onCleared?: (reason: "sign-out" | "expired") => void | Promise<void>;
};

/** Marks requests that need the API's cookie CSRF guard (refresh / sign-out). */
const csrfHeaders = { "X-Requested-With": "slg" } as const;
const REFRESH_LEAD_MS = 60_000;
const MIN_TIMER_MS = 5_000;

export function lockoutMessage(retryAfterSeconds?: number): string {
  if (!retryAfterSeconds || retryAfterSeconds < 1) return "Too many failed attempts. Try again later.";
  const minutes = Math.ceil(retryAfterSeconds / 60);
  return minutes <= 1
    ? "Too many failed attempts. Try again in about a minute."
    : `Too many failed attempts. Try again in about ${minutes} minutes.`;
}

function identityNetworkFailureResponse(apiBase: string): Response {
  return new Response(
    JSON.stringify({
      detail: `Cannot reach the API at ${apiBase}. Start it from StateLandGovernance/src/Api with dotnet run.`,
    }),
    { status: 503, headers: { "Content-Type": "application/json" } },
  );
}

export class IdentityClient {
  private session: IdentitySession | null = null;
  private inflight: Promise<IdentitySession | null> | null = null;
  private timer: unknown = null;
  private epoch = 0; // bumped on sign-out so a late refresh response cannot resurrect a cleared session
  private readonly listeners = new Set<() => void>();

  constructor(private readonly deps: IdentityDeps) {}

  current(): IdentitySession | null {
    if (!this.session) return null;
    // Keep a little grace so a request in flight at expiry still carries the token the server may accept (2 min skew);
    // an expired token is simply refreshed by the retry path.
    return this.session;
  }

  subscribe(listener: () => void): () => void {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  }

  private emit() { for (const l of this.listeners) l(); }

  private set(session: IdentitySession) {
    this.session = session;
    this.schedule(session);
    this.emit();
  }

  private schedule(session: IdentitySession) {
    if (this.timer != null) this.deps.clearTimer(this.timer);
    const remaining = Date.parse(session.expiresAtUtc) - this.deps.now();
    const lead = remaining > 2 * REFRESH_LEAD_MS ? REFRESH_LEAD_MS : remaining / 2;
    const delay = Math.max(MIN_TIMER_MS, remaining - lead);
    const epoch = this.epoch;
    this.timer = this.deps.setTimer(() => {
      if (epoch === this.epoch) void this.refresh();
    }, delay);
  }

  private async clear(reason: "sign-out" | "expired") {
    this.epoch++;
    this.session = null;
    this.inflight = null;
    if (this.timer != null) this.deps.clearTimer(this.timer);
    this.timer = null;
    this.emit();
    await this.deps.onCleared?.(reason);
  }

  async signUp(email: string, password: string, displayName: string): Promise<{ ok: true } | { ok: false; message: string }> {
    try {
      const response = await this.deps.fetch(`${this.deps.apiBase}/api/identity/sign-up`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ email, password, displayName }),
      });
      if (response.status === 202 || response.status === 200) return { ok: true };
      if (response.status === 409) return { ok: false, message: "An account with this email already exists." };
      try {
        const body = (await response.json()) as { detail?: string };
        return { ok: false, message: body.detail ?? "Sign-up could not be completed." };
      } catch {
        return { ok: false, message: "Sign-up could not be completed." };
      }
    } catch {
      return { ok: false, message: "Sign-up is unavailable. Please try again later." };
    }
  }

  async verifyEmail(token: string): Promise<{ ok: true; message: string } | { ok: false; message: string }> {
    try {
      const response = await this.deps.fetch(`${this.deps.apiBase}/api/identity/verify-email`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ token }),
      });
      const body = (await response.json()) as { message?: string; detail?: string };
      if (response.ok) return { ok: true, message: body.message ?? "Email confirmed." };
      return { ok: false, message: body.detail ?? "This verification link is invalid or has expired." };
    } catch {
      return { ok: false, message: "Verification is unavailable. Please try again later." };
    }
  }

  async signIn(username: string, password: string): Promise<SignInResult> {
    let response: Response;
    try {
      response = await this.deps.fetch(`${this.deps.apiBase}/api/identity/sign-in`, {
        method: "POST",
        credentials: "include",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ username, password }),
      });
    } catch {
      return { ok: false, kind: "unavailable", message: "Sign-in is unavailable. Please try again or contact your administrator." };
    }
    if (response.status === 429) {
      const retry = Number(response.headers.get("Retry-After"));
      const seconds = Number.isFinite(retry) && retry > 0 ? retry : undefined;
      return { ok: false, kind: "locked", message: lockoutMessage(seconds), retryAfterSeconds: seconds };
    }
    // One message for a wrong password AND an unknown username (and a disabled account): never reveal which.
    if (response.status === 401 || response.status === 400) {
      return { ok: false, kind: "invalid", message: "Incorrect username or password." };
    }
    if (!response.ok) {
      return { ok: false, kind: "unavailable", message: "Sign-in is unavailable. Please try again or contact your administrator." };
    }
    const session = (await response.json()) as IdentitySession;
    this.epoch++;
    this.set(session);
    await this.deps.onSession?.(session);
    return { ok: true, session };
  }

  /** One refresh at a time: concurrent callers share the same promise. Resolves null when there is no usable session. */
  refresh(): Promise<IdentitySession | null> {
    if (this.inflight) return this.inflight;
    const epoch = this.epoch;
    let run!: Promise<IdentitySession | null>;
    run = (async (): Promise<IdentitySession | null> => {
      try {
        const response = await this.deps.fetch(`${this.deps.apiBase}/api/identity/refresh`, {
          method: "POST",
          credentials: "include",
          headers: { ...csrfHeaders },
        });
        if (epoch !== this.epoch) return this.session; // signed out / signed in again while waiting
        if (response.status === 401 || response.status === 403) {
          if (this.session) await this.clear("expired");
          return null;
        }
        if (!response.ok) return this.session; // transient: keep what we have, the timer or the next 401 will retry
        const session = (await response.json()) as IdentitySession;
        this.set(session);
        await this.deps.onSession?.(session);
        return session;
      } catch {
        return this.session; // network error is not a sign-out
      } finally {
        if (this.inflight === run) this.inflight = null;
      }
    })();
    this.inflight = run;
    return run;
  }

  /** Page-load restore: the HttpOnly cookie is the only thing that survives a reload. */
  restore(): Promise<IdentitySession | null> {
    return this.refresh();
  }

  async signOut(): Promise<void> {
    const token = this.session?.accessToken;
    try {
      if (token) {
        await this.deps.fetch(`${this.deps.apiBase}/api/identity/sign-out`, {
          method: "POST",
          credentials: "include",
          headers: { Authorization: `Bearer ${token}`, ...csrfHeaders },
        });
      }
    } catch {
      // The server session also expires on its own; the local state is cleared regardless.
    } finally {
      await this.clear("sign-out");
    }
  }

  async changePassword(currentPassword: string, newPassword: string): Promise<ChangePasswordResult> {
    const call = async () =>
      this.fetchWithAuth(`${this.deps.apiBase}/api/identity/change-password`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ currentPassword, newPassword }),
      });
    let response: Response;
    try { response = await call(); } catch { return { ok: false, message: "The password could not be changed. Please try again." }; }
    if (response.status === 204 || response.ok) {
      // Other sessions were revoked by the server; ours continues, so renew the cookie-backed session.
      await this.refresh();
      return { ok: true };
    }
    if (response.status === 429) return { ok: false, message: lockoutMessage(Number(response.headers.get("Retry-After")) || undefined) };
    if (response.status === 400) {
      try {
        const body = (await response.json()) as { detail?: string };
        if (body.detail) return { ok: false, message: body.detail };
      } catch { /* fall through */ }
    }
    return { ok: false, message: "The password could not be changed. Please try again." };
  }

  /**
   * fetch with the current identity token. A 401 triggers exactly one (shared) refresh and exactly one retry;
   * if that also fails the session is cleared and the original 401 is returned.
   */
  async fetchWithAuth(input: string, init: RequestInit = {}): Promise<Response> {
    const send = (token: string | null) => {
      const headers = new Headers(init.headers);
      if (token) headers.set("Authorization", `Bearer ${token}`);
      return this.deps.fetch(input, { ...init, headers });
    };

    let first: Response;
    try {
      first = await send(this.session?.accessToken ?? null);
    } catch {
      return identityNetworkFailureResponse(this.deps.apiBase);
    }
    if (first.status !== 401) return first;
    const renewed = await this.refresh();
    if (!renewed) {
      if (this.session) await this.clear("expired");
      return first;
    }
    try {
      const second = await send(renewed.accessToken);
      if (second.status === 401) await this.clear("expired");
      return second;
    } catch {
      return identityNetworkFailureResponse(this.deps.apiBase);
    }
  }
}
