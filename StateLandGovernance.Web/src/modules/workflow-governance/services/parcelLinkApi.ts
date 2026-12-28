import { apiGet, apiPost, apiPut } from "@/lib/apiClient";
import { workflowDevelopmentHeaders, workflowAuthRole } from "./workflowDevelopmentHeaders";

/** The officer-confirmed link between a case and one C1 parcel, as C3 returns it. */
export interface ParcelLinkEvent {
  eventType: "ParcelLinkConfirmed" | "ParcelLinkChanged" | "ParcelLinkRevoked" | string;
  actorId: string;
  previousParcelId?: string | null;
  parcelId?: string | null;
  reason: string;
  occurredAtUtc: string;
}
export interface ParcelLinkState {
  caseId: string;
  /** Send this back as expectedRevision; it changes with every confirm or revoke. 0 means no link was ever recorded. */
  revision: number;
  active?: { linkId: string; parcelId: string; confirmedByActorId: string; confirmedAtUtc: string; reason: string; source: string } | null;
  history: ParcelLinkEvent[];
  /** None, ParcelConfirmed, NotCoveredByC1 or NotCoveredStale. Older servers omit it; read it through parcelLinkState(). */
  state?: "None" | "ParcelConfirmed" | "NotCoveredByC1" | "NotCoveredStale" | string;
  /** The officer's "C1 has no parcel for this proposal" declaration (development assumption, pending owner confirmation). */
  notCovered?: { linkId: string; declaredByActorId: string; declaredAtUtc: string; reason: string; boundSnapshotId: string; stale: boolean } | null;
}

/** The state the page shows: a confirmed parcel, a current declaration, a stale declaration, or none. */
export function parcelLinkState(link: ParcelLinkState | null | undefined): "None" | "ParcelConfirmed" | "NotCoveredByC1" | "NotCoveredStale" {
  if (!link) return "None";
  if (link.state === "NotCoveredByC1" || link.state === "NotCoveredStale") return link.state;
  return link.active ? "ParcelConfirmed" : "None";
}

/** Shown on the case page, the screening panel and the Commissioner review when no C1 parcel is used. Never shown to the applicant. */
export const NO_C1_SPATIAL_EVIDENCE_LABEL = "No C1 spatial evidence";
export const NOT_COVERED_REASON_MIN = 10;
/** Returns a plain message when the declaration cannot be sent, or null when it is fine. */
export function notCoveredReasonProblem(reason: string): string | null {
  const text = reason.trim();
  if (!text) return "Write why C1 has no parcel for this proposal.";
  if (text.length < NOT_COVERED_REASON_MIN) return `Write at least ${NOT_COVERED_REASON_MIN} characters explaining why C1 has no parcel for this proposal.`;
  if (text.length > 2000) return "Keep the reason under 2000 characters.";
  return null;
}

export interface DeclareNotCoveredBody { reason: string; expectedRevision: number }
export function declareNotCoveredBody(reason: string, current: ParcelLinkState | null): DeclareNotCoveredBody {
  return { reason: reason.trim(), expectedRevision: current?.revision ?? 0 };
}
export function declareNotCovered(caseId: string, body: DeclareNotCoveredBody): Promise<ParcelLinkState> {
  return apiPost(`${path(caseId)}/not-covered`, body, workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
}
export interface ConfirmParcelLinkBody {
  parcelId: string;
  reason: string;
  expectedRevision: number;
  acknowledgeStaleScreening: boolean;
}

const path = (caseId: string) => `/api/workflow-governance/cases/${encodeURIComponent(caseId)}/parcel-link`;

export function getParcelLink(caseId: string): Promise<ParcelLinkState> {
  return apiGet(path(caseId), workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
}

/** Builds the PUT body from what the officer sees. The reason is trimmed; the revision comes from the last read. */
export function confirmParcelLinkBody(parcelId: string, reason: string, current: ParcelLinkState | null, acknowledgeStaleScreening = false): ConfirmParcelLinkBody {
  return { parcelId, reason: reason.trim(), expectedRevision: current?.revision ?? 0, acknowledgeStaleScreening };
}

export function confirmParcelLink(caseId: string, body: ConfirmParcelLinkBody): Promise<ParcelLinkState> {
  return apiPut(path(caseId), body, workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
}

export const PARCEL_LINK_REASON_MAX = 2000;
/** Returns a plain message when the reason cannot be sent, or null when it is fine. */
export function parcelLinkReasonProblem(reason: string): string | null {
  const text = reason.trim();
  if (!text) return "Write why this parcel belongs to the case.";
  if (text.length > PARCEL_LINK_REASON_MAX) return `Keep the reason under ${PARCEL_LINK_REASON_MAX} characters.`;
  return null;
}

/** "2026-12-26T06:34:43Z" -> "2026-12-26 06:34 UTC". Avoids the browser's time zone so the officer and the record agree. */
export function formatConfirmedAt(utc: string): string {
  const match = /^(\d{4}-\d{2}-\d{2})T(\d{2}:\d{2})/.exec(utc);
  return match ? `${match[1]} ${match[2]} UTC` : utc;
}
