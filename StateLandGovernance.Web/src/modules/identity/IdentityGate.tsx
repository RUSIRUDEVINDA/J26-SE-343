"use client";

import { useEffect, useState, useSyncExternalStore, type ReactNode } from "react";
import { usePathname, useRouter } from "next/navigation";
import { guardDecision } from "./guard";
import { identityMode } from "./identityMode";
import { identityClient } from "./session";

/**
 * Central route guard. Legacy: renders children untouched (no effects, no requests).
 * Otherwise: restores the session from the refresh cookie once, then applies guardDecision on every navigation.
 */
export function IdentityGate({ children }: { children: ReactNode }) {
  const mode = identityMode();
  if (mode === "legacy") return <>{children}</>;
  return <ActiveGate mode={mode}>{children}</ActiveGate>;
}

function ActiveGate({ mode, children }: { mode: "dual" | "standard"; children: ReactNode }) {
  const client = identityClient();
  const router = useRouter();
  const pathname = usePathname() ?? "/";
  const [restoring, setRestoring] = useState(true);
  const session = useSyncExternalStore(
    (listener) => client.subscribe(listener),
    () => client.current(),
    () => null,
  );

  useEffect(() => {
    let live = true;
    void client.restore().finally(() => { if (live) setRestoring(false); });
    return () => { live = false; };
  }, [client]);

  const search = typeof window === "undefined" ? "" : window.location.search;
  const decision = guardDecision({
    mode,
    pathname,
    search,
    restoring,
    user: session ? { tokenRole: session.user.tokenRole, home: session.user.home } : null,
  });

  useEffect(() => {
    if (decision.action === "redirect") router.replace(decision.to);
  }, [decision.action, decision.action === "redirect" ? decision.to : "", router]);

  if (decision.action !== "allow") {
    return <p role="status" style={{ padding: "2rem", font: "inherit" }}>{decision.action === "wait" ? "Restoring your session…" : "Redirecting…"}</p>;
  }
  return (
    <>
      {session && <IdentityBar />}
      {children}
    </>
  );
}

function IdentityBar() {
  const client = identityClient();
  const router = useRouter();
  const session = useSyncExternalStore(
    (l) => client.subscribe(l),
    () => client.current(),
    () => null,
  );
  const [busy, setBusy] = useState(false);
  if (!session) return null;
  return (
    <div
      data-testid="identity-bar"
      style={{ display: "flex", gap: "0.75rem", alignItems: "center", justifyContent: "flex-end", padding: "0.35rem 1rem", fontSize: "0.85rem", background: "#f3f4f6", borderBottom: "1px solid #d1d5db" }}
    >
      <span>Signed in as <strong>{session.user.displayName}</strong> ({session.user.role})</span>
      <button type="button" onClick={() => router.push("/identity/change-password")}>Change password</button>
      <button
        type="button"
        disabled={busy}
        onClick={async () => {
          setBusy(true);
          await client.signOut();
          router.replace("/sign-in");
        }}
      >
        {busy ? "Signing out…" : "Sign out"}
      </button>
    </div>
  );
}
