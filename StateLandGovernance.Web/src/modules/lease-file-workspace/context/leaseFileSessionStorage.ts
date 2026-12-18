import {
  EMPTY_FILE_SESSION,
  type LeaseFileSessionState,
  sessionStorageKey,
} from "../data/leaseWorkflow";
import { SUPPORTING_CERTIFICATE_ITEMS } from "../data/documentChecklists";

function parseSession(raw: string | null): LeaseFileSessionState | null {
  if (!raw) {
    return null;
  }
  try {
    const data = JSON.parse(raw) as Partial<LeaseFileSessionState>;
    return {
      accessChecked:
        data.accessChecked && typeof data.accessChecked === "object"
          ? data.accessChecked
          : {},
      includeChecked:
        data.includeChecked && typeof data.includeChecked === "object"
          ? data.includeChecked
          : {},
      dsRecommendation:
        data.dsRecommendation === "recommend" ||
        data.dsRecommendation === "not"
          ? data.dsRecommendation
          : "",
      intakeStepDone: Boolean(data.intakeStepDone),
      clearanceStepDone: Boolean(data.clearanceStepDone),
      itemAttachments:
        data.itemAttachments && typeof data.itemAttachments === "object"
          ? data.itemAttachments
          : {},
    };
  } catch {
    return null;
  }
}

export function readFileSession(fileId: string): LeaseFileSessionState {
  if (typeof window === "undefined") {
    return { ...EMPTY_FILE_SESSION };
  }
  const parsed = parseSession(sessionStorage.getItem(sessionStorageKey(fileId)));
  return parsed ?? { ...EMPTY_FILE_SESSION };
}

export function writeFileSession(
  fileId: string,
  state: LeaseFileSessionState,
): void {
  if (typeof window === "undefined") {
    return;
  }
  sessionStorage.setItem(sessionStorageKey(fileId), JSON.stringify(state));
}

export function defaultIncludeChecked(): Record<string, boolean> {
  return Object.fromEntries(
    SUPPORTING_CERTIFICATE_ITEMS.map((item) => [item.id, false]),
  );
}