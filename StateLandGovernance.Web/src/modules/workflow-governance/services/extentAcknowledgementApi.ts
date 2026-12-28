import { apiPost } from "@/lib/apiClient";
import type { CaseScreeningState } from "../types/caseScreening";
import { workflowAuthRole, workflowDevelopmentHeaders } from "./workflowDevelopmentHeaders";

export const extentAcknowledgementPath = (caseId: string) =>
  `/api/workflow-governance/cases/${encodeURIComponent(caseId)}/screening/extent-acknowledgement`;

export function extentAcknowledgementBody(state: CaseScreeningState, reason: string) {
  return { verifiedFactSnapshotId: state.verifiedFactSnapshotId, reason: reason.trim(), parcelId: state.parcelId };
}

/** Only the officer assigned to the case is accepted by the server; anyone else gets a 403. */
export function acknowledgeExtentDifference(state: CaseScreeningState, reason: string): Promise<CaseScreeningState> {
  return apiPost(extentAcknowledgementPath(state.caseId), extentAcknowledgementBody(state, reason),
    workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
}
