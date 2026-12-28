import { apiGet, apiPut } from "@/lib/apiClient";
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
