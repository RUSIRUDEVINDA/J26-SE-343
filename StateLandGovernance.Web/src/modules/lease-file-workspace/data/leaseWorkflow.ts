import { LEASE_FILE_WORKSPACE_BASE } from "@/shared/constants/navigation";
import type { ChecklistItem } from "./leaseProcedure";

export type LeaseWorkflowStepId =
  | "file-search"
  | "required-documents"
  | "agency-clearance"
  | "procedure-progress";

export type LeaseWorkflowStep = {
  id: LeaseWorkflowStepId;
  label: string;
  shortLabel: string;
  href: string;
};

export const LEASE_WORKFLOW_STEPS: LeaseWorkflowStep[] = [
  {
    id: "file-search",
    label: "Select lease file",
    shortLabel: "File",
    href: `${LEASE_FILE_WORKSPACE_BASE}/file-search`,
  },
  {
    id: "required-documents",
    label: "Required documents",
    shortLabel: "Documents",
    href: `${LEASE_FILE_WORKSPACE_BASE}/required-documents`,
  },
  {
    id: "agency-clearance",
    label: "Agency clearance",
    shortLabel: "Clearance",
    href: `${LEASE_FILE_WORKSPACE_BASE}/agency-clearance`,
  },
  {
    id: "procedure-progress",
    label: "Procedure progress",
    shortLabel: "Progress",
    href: `${LEASE_FILE_WORKSPACE_BASE}/procedure-progress`,
  },
];

export type DsRecommendation = "recommend" | "not" | "";

export type ChecklistAttachmentMeta = {
  attachmentId?: string;
  fileName: string;
  size: number;
  mimeType: string;
  attachedAt: string;
};

export const CHECKLIST_ATTACHMENT_ACCEPT =
  ".pdf,.jpg,.jpeg,.png,.doc,.docx,application/pdf,image/*";

export const MAX_CHECKLIST_ATTACHMENT_BYTES = 15 * 1024 * 1024;

export type LeaseFileSessionState = {
  accessChecked: Record<string, boolean>;
  includeChecked: Record<string, boolean>;
  dsRecommendation: DsRecommendation;
  /** User confirmed intake and moved to clearance step. */
  intakeStepDone: boolean;
  clearanceStepDone: boolean;
  itemAttachments: Record<string, ChecklistAttachmentMeta[]>;
};

export const EMPTY_FILE_SESSION: LeaseFileSessionState = {
  accessChecked: {},
  includeChecked: {},
  dsRecommendation: "",
  intakeStepDone: false,
  clearanceStepDone: false,
  itemAttachments: {},
};

export function sessionStorageKey(fileId: string): string {
  return `lease-file-workspace:fileState:${fileId}`;
}

export function isIntakeEssentialsComplete(
  intakeItems: ChecklistItem[],
  accessChecked: Record<string, boolean>,
): boolean {
  const essential = intakeItems.filter((i) => i.essential);
  if (essential.length === 0) {
    return false;
  }
  return essential.every((i) => accessChecked[i.id]);
}

export function workflowStepIndex(stepId: LeaseWorkflowStepId): number {
  return LEASE_WORKFLOW_STEPS.findIndex((s) => s.id === stepId);
}

export function nextWorkflowStep(
  stepId: LeaseWorkflowStepId,
): LeaseWorkflowStep | null {
  const index = workflowStepIndex(stepId);
  if (index < 0 || index >= LEASE_WORKFLOW_STEPS.length - 1) {
    return null;
  }
  return LEASE_WORKFLOW_STEPS[index + 1] ?? null;
}

export function prevWorkflowStep(
  stepId: LeaseWorkflowStepId,
): LeaseWorkflowStep | null {
  const index = workflowStepIndex(stepId);
  if (index <= 0) {
    return null;
  }
  return LEASE_WORKFLOW_STEPS[index - 1] ?? null;
}