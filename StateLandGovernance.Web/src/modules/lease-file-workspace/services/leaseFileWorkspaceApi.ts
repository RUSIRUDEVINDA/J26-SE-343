import {
  apiDelete,
  apiDownloadBlob,
  apiGet,
  apiPost,
  apiPostFormData,
  apiPut,
} from "@/lib/apiClient";
import type { ClearanceSnapshots, ProcedureStageId } from "../data/leaseProcedure";
import type {
  CreateLeaseFileInput,
  LeaseFilePurpose,
  LeaseFileRecord,
} from "../data/leaseFileTypes";
import type {
  ChecklistAttachmentMeta,
  DsRecommendation,
  LeaseFileSessionState,
} from "../data/leaseWorkflow";

const BASE = "/api/v1/lease-file-workspace";
export const LEASE_FILE_ACTOR_HEADER = "X-Lease-File-Workspace-Actor";
const ACTOR_ID = "demo-officer";

type ApiCapabilities = { enabled: boolean; persistence: string };

type ApiSummary = {
  id: string;
  name: string;
  leadFileNo: string;
  district: string;
  divisionalSecretariat: string;
  purpose: string;
  procedureStage: string;
};

type ApiClearanceRow = { id: string; reference: string; summary: string };

type ApiDetail = {
  id: string;
  name: string;
  leadFileNo: string;
  district: string;
  divisionalSecretariat: string;
  gnDivision: string;
  idNo: string;
  dsFileNo: string;
  dsFileYear: string;
  provFileNo: string;
  provFileYear: string;
  leadFileNoDetail: string;
  leadFileYear: string;
  purpose: string;
  procedureStage: string;
  requiresMinisterApproval: boolean;
  kachcharyQualified?: boolean | null;
  clearanceSnapshots: {
    divisionalSecretariat: ApiClearanceRow[];
    provincialLandCommissioner: ApiClearanceRow[];
    landCommissionerGeneral: ApiClearanceRow[];
    otherAgencies: ApiClearanceRow[];
  };
  intakeCheckedIds: string[];
};

type ApiAttachmentMeta = {
  id: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  uploadedUtc: string;
};

export type ApiWorkflow = {
  leaseFileId: string;
  actorId: string;
  accessChecked: Record<string, boolean>;
  includeChecked: Record<string, boolean>;
  dsRecommendation: string;
  intakeStepDone: boolean;
  clearanceStepDone: boolean;
  purposeOverride: string | null;
  itemAttachments: Record<string, ApiAttachmentMeta[]>;
  updatedUtc: string;
};

export type UpdateApiWorkflow = {
  accessChecked?: Record<string, boolean>;
  includeChecked?: Record<string, boolean>;
  dsRecommendation?: string;
  intakeStepDone?: boolean;
  clearanceStepDone?: boolean;
  purposeOverride?: string | null;
};

function authRole() {
  return process.env.NODE_ENV === "development" ? "none" : ("officer" as const);
}

function actorHeaders(): HeadersInit {
  return { [LEASE_FILE_ACTOR_HEADER]: ACTOR_ID };
}

export function attachmentDownloadPath(fileId: string, attachmentId: string): string {
  const base = process.env.NEXT_PUBLIC_API_BASE_URL?.replace(/\/$/, "") ?? "http://localhost:5264";
  return `${base}${BASE}/files/${encodeURIComponent(fileId)}/attachments/${encodeURIComponent(attachmentId)}`;
}

export async function fetchLeaseFileCapabilities(): Promise<ApiCapabilities | null> {
  try {
    return await apiGet<ApiCapabilities>(
      `${BASE}/capabilities`,
      { cache: "no-store", headers: actorHeaders() },
      authRole(),
    );
  } catch {
    return null;
  }
}

export async function searchLeaseFiles(query: {
  id?: string;
  name?: string;
  leadFile?: string;
  district?: string;
  ds?: string;
}): Promise<ApiSummary[]> {
  const params = new URLSearchParams();
  if (query.id) params.set("id", query.id);
  if (query.name) params.set("name", query.name);
  if (query.leadFile) params.set("leadFile", query.leadFile);
  if (query.district) params.set("district", query.district);
  if (query.ds) params.set("ds", query.ds);
  const qs = params.toString();
  return apiGet<ApiSummary[]>(
    `${BASE}/files${qs ? `?${qs}` : ""}`,
    { cache: "no-store", headers: actorHeaders() },
    authRole(),
  );
}

export async function createLeaseFile(
  body: CreateLeaseFileInput,
): Promise<ApiDetail> {
  return apiPost<ApiDetail>(
    `${BASE}/files`,
    body,
    { headers: actorHeaders() },
    authRole(),
  );
}

export async function fetchLeaseFileDetail(
  fileId: string,
): Promise<ApiDetail | null> {
  try {
    return await apiGet<ApiDetail>(
      `${BASE}/files/${encodeURIComponent(fileId)}`,
      { cache: "no-store", headers: actorHeaders() },
      authRole(),
    );
  } catch {
    return null;
  }
}

export async function fetchLeaseFileWorkflow(
  fileId: string,
): Promise<ApiWorkflow | null> {
  try {
    return await apiGet<ApiWorkflow>(
      `${BASE}/files/${encodeURIComponent(fileId)}/workflow`,
      { cache: "no-store", headers: actorHeaders() },
      authRole(),
    );
  } catch {
    return null;
  }
}

export async function putLeaseFileWorkflow(
  fileId: string,
  body: UpdateApiWorkflow,
): Promise<ApiWorkflow> {
  return apiPut<ApiWorkflow>(
    `${BASE}/files/${encodeURIComponent(fileId)}/workflow`,
    body,
    { headers: actorHeaders() },
    authRole(),
  );
}

export async function uploadChecklistAttachment(
  fileId: string,
  itemId: string,
  file: File,
): Promise<ApiAttachmentMeta> {
  const form = new FormData();
  form.append("file", file);
  return apiPostFormData<ApiAttachmentMeta>(
    `${BASE}/files/${encodeURIComponent(fileId)}/checklist-items/${encodeURIComponent(itemId)}/attachments`,
    form,
    { headers: actorHeaders() },
    authRole(),
  );
}

export async function deleteChecklistAttachment(
  fileId: string,
  attachmentId: string,
): Promise<void> {
  await apiDelete(
    `${BASE}/files/${encodeURIComponent(fileId)}/attachments/${encodeURIComponent(attachmentId)}`,
    { headers: actorHeaders() },
    authRole(),
  );
}

export async function downloadChecklistAttachment(
  fileId: string,
  attachmentId: string,
): Promise<Blob> {
  return apiDownloadBlob(
    `${BASE}/files/${encodeURIComponent(fileId)}/attachments/${encodeURIComponent(attachmentId)}`,
    authRole(),
    { headers: actorHeaders() },
  );
}

function mapPurpose(value: string): LeaseFilePurpose {
  const allowed: LeaseFilePurpose[] = [
    "Residential",
    "Commercial",
    "Agricultural",
    "Other",
  ];
  return allowed.includes(value as LeaseFilePurpose)
    ? (value as LeaseFilePurpose)
    : "Other";
}

function mapClearances(
  snapshots: ApiDetail["clearanceSnapshots"],
): ClearanceSnapshots {
  return {
    divisionalSecretariat: snapshots.divisionalSecretariat.map((r) => ({
      id: r.id,
      reference: r.reference,
      summary: r.summary,
    })),
    provincialLandCommissioner: snapshots.provincialLandCommissioner.map(
      (r) => ({
        id: r.id,
        reference: r.reference,
        summary: r.summary,
      }),
    ),
    landCommissionerGeneral: snapshots.landCommissionerGeneral.map((r) => ({
      id: r.id,
      reference: r.reference,
      summary: r.summary,
    })),
    otherAgencies: snapshots.otherAgencies.map((r) => ({
      id: r.id,
      reference: r.reference,
      summary: r.summary,
    })),
  };
}

export function mapApiDetailToRecord(detail: ApiDetail): LeaseFileRecord {
  return {
    id: detail.id,
    name: detail.name,
    leadFileNo: detail.leadFileNo,
    district: detail.district,
    divisionalSecretariat: detail.divisionalSecretariat,
    gnDivision: detail.gnDivision,
    idNo: detail.idNo,
    dsFileNo: detail.dsFileNo,
    dsFileYear: detail.dsFileYear,
    provFileNo: detail.provFileNo,
    provFileYear: detail.provFileYear,
    leadFileNoDetail: detail.leadFileNoDetail,
    leadFileYear: detail.leadFileYear,
    purpose: mapPurpose(detail.purpose),
    procedureStage: detail.procedureStage as ProcedureStageId,
    requiresMinisterApproval: detail.requiresMinisterApproval,
    kachcharyQualified: detail.kachcharyQualified ?? undefined,
    clearanceSnapshots: mapClearances(detail.clearanceSnapshots),
    intakeCheckedIds: detail.intakeCheckedIds,
  };
}

export function mapSummaryToPartialRecord(
  summary: ApiSummary,
): LeaseFileRecord {
  return {
    id: summary.id,
    name: summary.name,
    leadFileNo: summary.leadFileNo,
    district: summary.district,
    divisionalSecretariat: summary.divisionalSecretariat,
    gnDivision: "",
    idNo: "",
    dsFileNo: "",
    dsFileYear: "",
    provFileNo: "",
    provFileYear: "",
    leadFileNoDetail: "",
    leadFileYear: "",
    purpose: mapPurpose(summary.purpose),
    procedureStage: summary.procedureStage as ProcedureStageId,
    clearanceSnapshots: {
      divisionalSecretariat: [],
      provincialLandCommissioner: [],
      landCommissionerGeneral: [],
      otherAgencies: [],
    },
  };
}

function mapItemAttachments(
  raw: Record<string, ApiAttachmentMeta[]>,
): Record<string, ChecklistAttachmentMeta[]> {
  const out: Record<string, ChecklistAttachmentMeta[]> = {};
  for (const [itemId, list] of Object.entries(raw ?? {})) {
    out[itemId] = list.map((a) => ({
      attachmentId: a.id,
      fileName: a.fileName,
      size: a.sizeBytes,
      mimeType: a.contentType,
      attachedAt: a.uploadedUtc,
    }));
  }
  return out;
}

export function workflowToSessionState(workflow: ApiWorkflow): LeaseFileSessionState {
  let dsRecommendation: DsRecommendation = "";
  if (workflow.dsRecommendation === "recommend") {
    dsRecommendation = "recommend";
  } else if (workflow.dsRecommendation === "not") {
    dsRecommendation = "not";
  }
  return {
    accessChecked: { ...workflow.accessChecked },
    includeChecked: { ...workflow.includeChecked },
    dsRecommendation,
    intakeStepDone: workflow.intakeStepDone,
    clearanceStepDone: workflow.clearanceStepDone,
    itemAttachments: mapItemAttachments(workflow.itemAttachments ?? {}),
  };
}