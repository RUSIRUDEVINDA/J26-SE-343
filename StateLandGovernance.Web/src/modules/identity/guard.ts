import type { IdentityMode } from "./identityMode";

export type GuardUser = { tokenRole: string; home: string } | null;
export type GuardDecision = { action: "allow" } | { action: "wait" } | { action: "redirect"; to: string };

/** Routes that stay reachable without a session. Everything else needs sign-in once the web identity mode is not legacy. */
const PUBLIC_EXACT = new Set([
  "/",
  "/sign-in",
  "/identity/sign-up",
  "/identity/verify-email",
]);

export function isPublicRoute(pathname: string): boolean {
  const p = pathname.length > 1 ? pathname.replace(/\/+$/, "") : pathname;
  return PUBLIC_EXACT.has(p);
}

/** Applicant-only and officer-only parts of the C3 area. Other areas only need a session (C4 does its own server-side admission). */
export function requiredRole(pathname: string): "Applicant" | "Officer" | null {
  if (pathname === "/workflow-governance/applicant" || pathname.startsWith("/workflow-governance/applicant/")) return "Applicant";
  if (pathname === "/workflow-governance/ocr-demo" || pathname.startsWith("/workflow-governance/ocr-demo/")) return null; // any signed-in user
  if (pathname === "/workflow-governance" || pathname.startsWith("/workflow-governance/")) return "Officer";
  return null;
}

export function safeReturnPath(value: string | null | undefined): string | null {
  if (!value || !value.startsWith("/") || value.startsWith("//") || value.includes("\\") || value.startsWith("/sign-in")) return null;
  return value;
}

export function signInPath(pathname: string, search = ""): string {
  const target = safeReturnPath(pathname + search);
  return target ? `/sign-in?returnTo=${encodeURIComponent(target)}` : "/sign-in";
}

export function guardDecision(input: {
  mode: IdentityMode;
  pathname: string;
  search?: string;
  restoring: boolean;
  user: GuardUser;
}): GuardDecision {
  if (input.mode === "legacy") return { action: "allow" };
  if (isPublicRoute(input.pathname)) return { action: "allow" };
  if (input.restoring) return { action: "wait" };
  if (!input.user) {
    // Dual keeps the old development login working: without an identity session the legacy pages decide for themselves.
    return input.mode === "dual" ? { action: "allow" } : { action: "redirect", to: signInPath(input.pathname, input.search) };
  }
  const need = requiredRole(input.pathname);
  if (need && input.user.tokenRole !== need) return { action: "redirect", to: input.user.home || "/" };
  return { action: "allow" };
}
