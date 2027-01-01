"use client";

import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { getChecklistForPurpose } from "../data/documentChecklists";
import type { ProcedureStageId } from "../data/leaseProcedure";
import {
  isIntakeEssentialsComplete,
  MAX_CHECKLIST_ATTACHMENT_BYTES,
  type ChecklistAttachmentMeta,
  type DsRecommendation,
  type LeaseFileSessionState,
  type LeaseWorkflowStepId,
} from "../data/leaseWorkflow";
import type {
  CreateLeaseFileInput,
  LeaseFilePurpose,
  LeaseFileRecord,
} from "../data/leaseFileTypes";
import {
  createLeaseFile,
  deleteChecklistAttachment,
  fetchLeaseFileCapabilities,
  fetchLeaseFileDetail,
  fetchLeaseFileWorkflow,
  mapApiDetailToRecord,
  mapSummaryToPartialRecord,
  putLeaseFileWorkflow,
  searchLeaseFiles,
  uploadChecklistAttachment,
  workflowToSessionState,
} from "../services/leaseFileWorkspaceApi";
import {
  defaultIncludeChecked,
  readFileSession,
  writeFileSession,
} from "./leaseFileSessionStorage";

const STORAGE_KEY = "lease-file-workspace:selectedFileId";
const PURPOSE_STORAGE_KEY = "lease-file-workspace:purposeOverride";

type LeaseFileWorkspaceContextValue = {
  selectedFileId: string | null;
  selectedRecord: LeaseFileRecord | null;
  leaseFiles: LeaseFileRecord[];
  apiPersistence: boolean;
  apiReachable: boolean;
  purpose: LeaseFilePurpose;
  procedureStage: ProcedureStageId | null;
  fileSession: LeaseFileSessionState;
  setSelectedFileId: (id: string | null) => void;
  setPurposeOverride: (purpose: LeaseFilePurpose | null) => void;
  setAccessChecked: (itemId: string, checked: boolean) => void;
  setIncludeChecked: (itemId: string, checked: boolean) => void;
  setDsRecommendation: (value: DsRecommendation) => void;
  attachChecklistDocument: (itemId: string, file: File) => Promise<string | null>;
  removeChecklistDocument: (
    itemId: string,
    attachment: ChecklistAttachmentMeta,
  ) => Promise<void>;
  createLeaseFileRecord: (
    input: CreateLeaseFileInput,
  ) => Promise<LeaseFileRecord | null>;
  completeIntakeAndContinue: () => boolean;
  completeClearanceAndContinue: () => boolean;
  isStepComplete: (stepId: LeaseWorkflowStepId) => boolean;
  intakeEssentialsComplete: boolean;
  refreshLeaseFiles: (query?: LeaseFileSearchQuery) => Promise<void>;
};

export type LeaseFileSearchQuery = {
  id?: string;
  name?: string;
  leadFile?: string;
  district?: string;
  ds?: string;
};

const LeaseFileWorkspaceContext =
  createContext<LeaseFileWorkspaceContextValue | null>(null);

function readStoredFileId(catalog: LeaseFileRecord[]): string | null {
  if (typeof window === "undefined") {
    return catalog[0]?.id ?? null;
  }
  const stored = sessionStorage.getItem(STORAGE_KEY);
  if (stored && catalog.some((f) => f.id === stored)) {
    return stored;
  }
  return catalog[0]?.id ?? null;
}

function readStoredPurposeOverride(): LeaseFilePurpose | null {
  if (typeof window === "undefined") {
    return null;
  }
  const raw = sessionStorage.getItem(PURPOSE_STORAGE_KEY);
  if (!raw) {
    return null;
  }
  const allowed: LeaseFilePurpose[] = [
    "Residential",
    "Commercial",
    "Agricultural",
    "Other",
  ];
  return allowed.includes(raw as LeaseFilePurpose)
    ? (raw as LeaseFilePurpose)
    : null;
}

function seedAccessFromMock(
  record: LeaseFileRecord,
  purpose: LeaseFilePurpose,
): Record<string, boolean> {
  const intakeItems = getChecklistForPurpose(purpose);
  const prefill = record.intakeCheckedIds ?? [];
  return Object.fromEntries(
    intakeItems.map((item) => [item.id, prefill.includes(item.id)]),
  );
}

export function LeaseFileWorkspaceProvider({ children }: { children: ReactNode }) {
  const [apiPersistence, setApiPersistence] = useState(false);
  const [apiReachable, setApiReachable] = useState(false);
  const [leaseFiles, setLeaseFiles] = useState<LeaseFileRecord[]>([]);
  const [selectedFileId, setSelectedFileIdState] = useState<string | null>(null);
  const [purposeOverride, setPurposeOverrideState] =
    useState<LeaseFilePurpose | null>(null);
  const [fileSession, setFileSession] = useState<LeaseFileSessionState>({
    accessChecked: {},
    includeChecked: defaultIncludeChecked(),
    dsRecommendation: "",
    intakeStepDone: false,
    clearanceStepDone: false,
    itemAttachments: {},
  });
  const [hydrated, setHydrated] = useState(false);
  const [catalogVersion, setCatalogVersion] = useState(0);
  const saveTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const sessionRef = useRef(fileSession);
  sessionRef.current = fileSession;

  const mergeRecord = useCallback((record: LeaseFileRecord) => {
    setLeaseFiles((prev) => {
      const index = prev.findIndex((f) => f.id === record.id);
      if (index < 0) {
        return [...prev, record];
      }
      const next = [...prev];
      next[index] = { ...next[index], ...record };
      return next;
    });
    setCatalogVersion((v) => v + 1);
  }, []);

  const flushWorkflowToApi = useCallback(
    async (fileId: string, session: LeaseFileSessionState) => {
      if (!apiPersistence) {
        return;
      }
      try {
        const workflow = await putLeaseFileWorkflow(fileId, {
          accessChecked: session.accessChecked,
          includeChecked: session.includeChecked,
          dsRecommendation: session.dsRecommendation || undefined,
          intakeStepDone: session.intakeStepDone,
          clearanceStepDone: session.clearanceStepDone,
          purposeOverride: purposeOverride,
        });
        setFileSession((prev) => ({
          ...workflowToSessionState(workflow),
          itemAttachments: prev.itemAttachments,
        }));
      } catch {
        writeFileSession(fileId, session);
      }
    },
    [apiPersistence, purposeOverride],
  );

  const scheduleWorkflowSave = useCallback(
    (fileId: string, session: LeaseFileSessionState) => {
      writeFileSession(fileId, session);
      if (!apiPersistence) {
        return;
      }
      if (saveTimerRef.current) {
        clearTimeout(saveTimerRef.current);
      }
      saveTimerRef.current = setTimeout(() => {
        void flushWorkflowToApi(fileId, session);
      }, 300);
    },
    [apiPersistence, flushWorkflowToApi],
  );

  const refreshLeaseFiles = useCallback(
    async (query: LeaseFileSearchQuery = {}) => {
      if (!apiPersistence) {
        return;
      }
      try {
        const summaries = await searchLeaseFiles(query);
        setLeaseFiles(summaries.map(mapSummaryToPartialRecord));
        setApiReachable(true);
      } catch {
        setLeaseFiles([]);
        setApiReachable(false);
      }
    },
    [apiPersistence],
  );

  useEffect(() => {
    let cancelled = false;
    (async () => {
      const caps = await fetchLeaseFileCapabilities();
      const enabled = caps?.enabled === true;
      if (!cancelled) {
        setApiPersistence(enabled);
        setApiReachable(enabled);
      }
      if (enabled) {
        try {
          const summaries = await searchLeaseFiles({});
          if (!cancelled) {
            setLeaseFiles(summaries.map(mapSummaryToPartialRecord));
            setApiReachable(true);
          }
        } catch {
          if (!cancelled) {
            setLeaseFiles([]);
            setApiReachable(false);
          }
        }
      }
      if (!cancelled) {
        setHydrated(true);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, []);

  useEffect(() => {
    if (!hydrated) {
      return;
    }
    setPurposeOverrideState(readStoredPurposeOverride());
    setSelectedFileIdState(readStoredFileId(leaseFiles));
  }, [hydrated, leaseFiles, catalogVersion]);

  const selectedRecord = useMemo(() => {
    if (!selectedFileId) {
      return null;
    }
    return leaseFiles.find((f) => f.id === selectedFileId) ?? null;
  }, [leaseFiles, selectedFileId]);

  const purpose: LeaseFilePurpose = useMemo(() => {
    if (purposeOverride) {
      return purposeOverride;
    }
    return selectedRecord?.purpose ?? "Residential";
  }, [purposeOverride, selectedRecord]);

  const procedureStage = selectedRecord?.procedureStage ?? null;

  useEffect(() => {
    if (!hydrated || !selectedFileId) {
      return;
    }

    let cancelled = false;

    (async () => {
      if (apiPersistence) {
        const detail = await fetchLeaseFileDetail(selectedFileId);
        if (detail && !cancelled) {
          mergeRecord(mapApiDetailToRecord(detail));
        }
        const workflow = await fetchLeaseFileWorkflow(selectedFileId);
        if (workflow && !cancelled) {
          setFileSession(workflowToSessionState(workflow));
          if (workflow.purposeOverride) {
            setPurposeOverrideState(workflow.purposeOverride as LeaseFilePurpose);
          }
          return;
        }
      }

      if (cancelled || !selectedRecord) {
        return;
      }

      const stored = readFileSession(selectedFileId);
      const purposeAtLoad = purposeOverride ?? selectedRecord.purpose;
      const hasStoredAccess = Object.keys(stored.accessChecked).length > 0;
      const accessChecked = hasStoredAccess
        ? stored.accessChecked
        : seedAccessFromMock(selectedRecord, purposeAtLoad);
      const includeChecked =
        Object.keys(stored.includeChecked).length > 0
          ? stored.includeChecked
          : defaultIncludeChecked();
      setFileSession({
        ...stored,
        accessChecked,
        includeChecked,
      });
    })();

    return () => {
      cancelled = true;
    };
  }, [
    hydrated,
    selectedFileId,
    apiPersistence,
    mergeRecord,
    selectedRecord?.id,
    purposeOverride,
    selectedRecord,
  ]);

  const persistSession = useCallback(
    (updater: (prev: LeaseFileSessionState) => LeaseFileSessionState) => {
      setFileSession((prev) => {
        const next = updater(prev);
        if (selectedFileId) {
          scheduleWorkflowSave(selectedFileId, next);
        }
        return next;
      });
    },
    [selectedFileId, scheduleWorkflowSave],
  );

  const setSelectedFileId = useCallback((id: string | null) => {
    setSelectedFileIdState(id);
    if (typeof window !== "undefined") {
      if (id) {
        sessionStorage.setItem(STORAGE_KEY, id);
      } else {
        sessionStorage.removeItem(STORAGE_KEY);
      }
    }
  }, []);

  const setPurposeOverride = useCallback(
    (nextPurpose: LeaseFilePurpose | null) => {
      setPurposeOverrideState(nextPurpose);
      if (typeof window !== "undefined") {
        if (nextPurpose) {
          sessionStorage.setItem(PURPOSE_STORAGE_KEY, nextPurpose);
        } else {
          sessionStorage.removeItem(PURPOSE_STORAGE_KEY);
        }
      }
      if (selectedFileId && apiPersistence) {
        const session = sessionRef.current;
        void flushWorkflowToApi(selectedFileId, session);
      }
    },
    [apiPersistence, flushWorkflowToApi, selectedFileId],
  );

  const intakeItems = useMemo(
    () => getChecklistForPurpose(purpose),
    [purpose],
  );

  const intakeEssentialsComplete = useMemo(
    () => isIntakeEssentialsComplete(intakeItems, fileSession.accessChecked),
    [intakeItems, fileSession.accessChecked],
  );

  const setAccessChecked = useCallback(
    (itemId: string, checked: boolean) => {
      persistSession((prev) => ({
        ...prev,
        accessChecked: { ...prev.accessChecked, [itemId]: checked },
      }));
    },
    [persistSession],
  );

  const setIncludeChecked = useCallback(
    (itemId: string, checked: boolean) => {
      persistSession((prev) => ({
        ...prev,
        includeChecked: { ...prev.includeChecked, [itemId]: checked },
      }));
    },
    [persistSession],
  );

  const setDsRecommendation = useCallback(
    (value: DsRecommendation) => {
      persistSession((prev) => ({
        ...prev,
        dsRecommendation: value,
      }));
    },
    [persistSession],
  );

  const refreshWorkflowFromApi = useCallback(
    async (fileId: string) => {
      const workflow = await fetchLeaseFileWorkflow(fileId);
      if (workflow) {
        setFileSession(workflowToSessionState(workflow));
      }
    },
    [],
  );

  const createLeaseFileRecord = useCallback(
    async (input: CreateLeaseFileInput): Promise<LeaseFileRecord | null> => {
      if (!apiPersistence) {
        return null;
      }
      try {
        const detail = await createLeaseFile(input);
        const record = mapApiDetailToRecord(detail);
        mergeRecord(record);
        setSelectedFileId(record.id);
        await refreshLeaseFiles({});
        return record;
      } catch {
        return null;
      }
    },
    [apiPersistence, mergeRecord, refreshLeaseFiles, setSelectedFileId],
  );

  const attachChecklistDocument = useCallback(
    async (itemId: string, file: File): Promise<string | null> => {
      if (file.size > MAX_CHECKLIST_ATTACHMENT_BYTES) {
        return `File is too large (max ${Math.round(MAX_CHECKLIST_ATTACHMENT_BYTES / (1024 * 1024))} MB).`;
      }
      if (!selectedFileId || !apiPersistence) {
        return "Connect to the API to upload attachments.";
      }
      try {
        await uploadChecklistAttachment(selectedFileId, itemId, file);
        await refreshWorkflowFromApi(selectedFileId);
        persistSession((prev) => ({
          ...prev,
          accessChecked: { ...prev.accessChecked, [itemId]: true },
        }));
        return null;
      } catch {
        return "Upload failed. Check the API and try again.";
      }
    },
    [selectedFileId, apiPersistence, refreshWorkflowFromApi, persistSession],
  );

  const removeChecklistDocument = useCallback(
    async (itemId: string, attachment: ChecklistAttachmentMeta) => {
      if (!selectedFileId) {
        return;
      }
      if (apiPersistence && attachment.attachmentId) {
        try {
          await deleteChecklistAttachment(
            selectedFileId,
            attachment.attachmentId,
          );
          await refreshWorkflowFromApi(selectedFileId);
          return;
        } catch {
          return;
        }
      }
      persistSession((prev) => {
        const list = prev.itemAttachments[itemId] ?? [];
        const nextList = list.filter((a) => a.fileName !== attachment.fileName);
        const nextAttachments = { ...prev.itemAttachments };
        if (nextList.length === 0) {
          delete nextAttachments[itemId];
        } else {
          nextAttachments[itemId] = nextList;
        }
        return { ...prev, itemAttachments: nextAttachments };
      });
    },
    [selectedFileId, apiPersistence, refreshWorkflowFromApi, persistSession],
  );

  const completeIntakeAndContinue = useCallback(() => {
    if (!intakeEssentialsComplete) {
      return false;
    }
    persistSession((prev) => ({
      ...prev,
      intakeStepDone: true,
    }));
    return true;
  }, [intakeEssentialsComplete, persistSession]);

  const completeClearanceAndContinue = useCallback(() => {
    if (fileSession.dsRecommendation !== "recommend") {
      return false;
    }
    persistSession((prev) => ({
      ...prev,
      clearanceStepDone: true,
    }));
    return true;
  }, [fileSession.dsRecommendation, persistSession]);

  useEffect(() => {
    if (!selectedRecord) {
      return;
    }
    const items = getChecklistForPurpose(purpose);
    persistSession((prev) => {
      let changed = false;
      const accessChecked = { ...prev.accessChecked };
      for (const item of items) {
        if (accessChecked[item.id] === undefined) {
          accessChecked[item.id] =
            selectedRecord.intakeCheckedIds?.includes(item.id) ?? false;
          changed = true;
        }
      }
      return changed ? { ...prev, accessChecked } : prev;
    });
  }, [purpose, selectedRecord, persistSession]);

  const isStepComplete = useCallback(
    (stepId: LeaseWorkflowStepId) => {
      switch (stepId) {
        case "file-search":
          return Boolean(selectedFileId);
        case "required-documents":
          return fileSession.intakeStepDone;
        case "agency-clearance":
          return fileSession.clearanceStepDone;
        case "procedure-progress":
          return fileSession.clearanceStepDone;
        default:
          return false;
      }
    },
    [selectedFileId, fileSession.intakeStepDone, fileSession.clearanceStepDone],
  );

  const value = useMemo(
    () => ({
      selectedFileId,
      selectedRecord,
      leaseFiles,
      apiPersistence,
      apiReachable,
      purpose,
      procedureStage,
      fileSession,
      setSelectedFileId,
      setPurposeOverride,
      setAccessChecked,
      setIncludeChecked,
      setDsRecommendation,
      attachChecklistDocument,
      removeChecklistDocument,
      completeIntakeAndContinue,
      completeClearanceAndContinue,
      isStepComplete,
      intakeEssentialsComplete,
      refreshLeaseFiles,
      createLeaseFileRecord,
    }),
    [
      selectedFileId,
      selectedRecord,
      leaseFiles,
      apiPersistence,
      apiReachable,
      purpose,
      procedureStage,
      fileSession,
      setSelectedFileId,
      setPurposeOverride,
      setAccessChecked,
      setIncludeChecked,
      setDsRecommendation,
      attachChecklistDocument,
      removeChecklistDocument,
      completeIntakeAndContinue,
      completeClearanceAndContinue,
      isStepComplete,
      intakeEssentialsComplete,
      refreshLeaseFiles,
      createLeaseFileRecord,
    ],
  );

  return (
    <LeaseFileWorkspaceContext.Provider value={value}>
      {children}
    </LeaseFileWorkspaceContext.Provider>
  );
}

export function useLeaseFileWorkspace(): LeaseFileWorkspaceContextValue {
  const ctx = useContext(LeaseFileWorkspaceContext);
  if (!ctx) {
    throw new Error(
      "useLeaseFileWorkspace must be used within LeaseFileWorkspaceProvider",
    );
  }
  return ctx;
}