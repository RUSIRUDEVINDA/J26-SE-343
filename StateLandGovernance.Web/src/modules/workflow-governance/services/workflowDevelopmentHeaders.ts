import type { LandIntelligenceApiAuthRole } from "@/lib/apiClient";
import { readDevelopmentSession } from "@/lib/developmentSession";
import { identityMode } from "../../identity/identityMode";
import { currentIdentitySession } from "../../identity/session";

/** Explicit localhost Development-only counterpart of the existing C3 server header scheme. */
export function workflowDevelopmentHeaders(role: LandIntelligenceApiAuthRole): RequestInit | undefined {
  if (identityMode() !== "legacy") {
    // Identity session: bearer token only. No X-Actor-* headers, no C1 demo tokens (see workflowAuthRole).
    const identity = currentIdentitySession();
    if (identity && role !== "none") {
      const isApplicant = identity.user.tokenRole === "Applicant";
      if ((role === "applicant") === isApplicant) return { headers: { Authorization: `Bearer ${identity.accessToken}` } };
    }
    if (identityMode() === "standard") return undefined;
  }
  if (process.env.NODE_ENV !== "development" || process.env.NEXT_PUBLIC_WORKFLOW_GOVERNANCE_DEV_AUTH !== "true"
    || typeof window === "undefined" || !["localhost", "127.0.0.1"].includes(window.location.hostname) || role === "none") return undefined;
  const session = readDevelopmentSession();
  if (!session?.user.actorId) return undefined;
  const sessionIsApplicant = session.user.role.toLowerCase() === "applicant";
  if ((role === "applicant") !== sessionIsApplicant) return undefined;
  return { headers: {
    Authorization: `Bearer ${session.accessToken}`,
    "X-Actor-Role": sessionIsApplicant ? "Applicant" : "Officer",
    "X-Actor-Id": session.user.actorId,
  } };
}

export function workflowAuthRole(role: LandIntelligenceApiAuthRole): LandIntelligenceApiAuthRole {
  // Standard never mints C1 demo/research tokens for C3 calls.
  if (identityMode() === "standard") return "none";
  // An explicitly selected C3 local session does not mint unrelated C1 tokens.
  return workflowDevelopmentHeaders(role) ? "none" : role;
}
