import { apiGet, apiPost } from "@/lib/apiClient";
import type { CaseScreeningState } from "../types/caseScreening";
import { workflowDevelopmentHeaders, workflowAuthRole } from "./workflowDevelopmentHeaders";

const path = (caseId: string) => `/api/workflow-governance/cases/${encodeURIComponent(caseId)}/screening`;
export function getCaseScreening(caseId: string, snapshotId?: string, parcelId?: string): Promise<CaseScreeningState> {
  const query = new URLSearchParams();
  if (snapshotId) query.set("snapshotId", snapshotId);
  if (parcelId) query.set("parcelId", parcelId);
  return apiGet(`${path(caseId)}?${query}`, workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
}
/** The run request body. It carries the parcel the state was read with, so a run never silently drops it. */
export function screeningRunBody(state: CaseScreeningState) {
  return { verifiedFactSnapshotId: state.verifiedFactSnapshotId, expectedCaseRevision: state.caseRevision, parcelId: state.parcelId };
}
export function runCaseScreening(state: CaseScreeningState): Promise<CaseScreeningState> {
  return apiPost(path(state.caseId), screeningRunBody(state), workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
}
