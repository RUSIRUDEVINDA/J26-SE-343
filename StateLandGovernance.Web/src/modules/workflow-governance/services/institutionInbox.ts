// The institution inbox: stages across cases that belong to the signed-in institution. The server decides which
// stages are shown (it matches the caller's own institution only). This file only shapes, filters and labels them.

export type InboxItem = {
  caseId: string; caseReference: string; landUse: string | null; extent: string | null; district: string | null;
  stageId: string; stageCode: string; stageName: string; institution: string;
  status: "Waiting" | "Decided"; outcome: string | null; waitingSinceUtc: string; waitingHours: number; decidedAtUtc: string | null;
  ruleIds: string[];
  // Lease period and purpose are the verified facts requested_lease_period and project_purpose. The due date is derived (see dueDateBasis).
  leasePeriod?: string | null; purpose?: string | null; dueDateUtc?: string | null; dueDateBasis?: string;
};
export type InboxFilter = "waiting" | "decided" | "all";

export const inboxPath = (filter: InboxFilter = "all") => `/api/workflow-governance/cases/institution-inbox?filter=${filter}`;
export const documentsPath = "/api/workflow-governance/cases/institution-documents";

/** Existing page that shows the restricted request and records the decision. The inbox never decides anything itself. */
export const stageHref = (item: Pick<InboxItem, "caseId" | "stageId">) =>
  `/workflow-governance/institutional/${encodeURIComponent(item.caseId)}/${encodeURIComponent(item.stageId)}`;

export function filterInbox(items: readonly InboxItem[], filter: InboxFilter): InboxItem[] {
  if (filter === "waiting") return items.filter((i) => i.status === "Waiting");
  if (filter === "decided") return items.filter((i) => i.status === "Decided");
  return [...items];
}

export function inboxCounts(items: readonly InboxItem[]) {
  return { waiting: items.filter((i) => i.status === "Waiting").length, decided: items.filter((i) => i.status === "Decided").length };
}

/** "3 h", "1 day 6 h", "12 days". Plain words for officers; never negative. */
export function waitingLabel(hours: number): string {
  const total = Math.max(0, Math.round(hours));
  if (total < 1) return "under 1 h";
  if (total < 24) return `${total} h`;
  const days = Math.floor(total / 24); const rest = total % 24;
  const dayText = `${days} day${days === 1 ? "" : "s"}`;
  return days >= 7 || rest === 0 ? dayText : `${dayText} ${rest} h`;
}

export const ruleLabel = (ruleIds: readonly string[]) => (ruleIds.length === 0 ? "Base workflow" : ruleIds.join(", "));
/** "12 Jan 2027" for a derived due date, or "not set" when the step has no configured days. */
export function dueDateLabel(item: Pick<InboxItem, "dueDateUtc">): string {
  if (!item.dueDateUtc) return "not set";
  const d = new Date(item.dueDateUtc);
  return Number.isNaN(d.getTime()) ? "not set" : d.toLocaleDateString("en-GB", { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" });
}

export const valueOrDash = (value: string | null | undefined) => (value && value.trim() ? value : "—");

export type RequiredDocument = { code: string; title: string; titlePending: boolean; applicability?: string | null; institution: string };
/** A title that is still pending is shown as such; the page never invents an official name. */
export const documentLabel = (d: RequiredDocument) => (d.titlePending ? `${d.title} (official title pending)` : d.title);
