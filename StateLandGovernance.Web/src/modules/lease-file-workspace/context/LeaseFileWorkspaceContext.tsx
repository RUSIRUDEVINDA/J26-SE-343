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
  type DsRecommendation,
  type LeaseFileSessionState,
  type LeaseWorkflowStepId,
} from "../data/leaseWorkflow";
import {
  getLeaseFileById,
  MOCK_LEASE_FILES,
  type LeaseFilePurpose,
  type MockLeaseFileRecord,
} from "../data/mockLeaseFiles";
import {
  fetchLeaseFileCapabilities,
  fetchLeaseFileDetail,
  fetchLeaseFileWorkflow,
  mapApiDetailToRecord,
  mapSummaryToPartialRecord,
  putLeaseFileWorkflow,
  searchLeaseFiles,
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
  selectedRecord: MockLeaseFileRecord | null;
  leaseFiles: MockLeaseFileRecord[];
  apiPersistence: boolean;
  purpose: LeaseFilePurpose;
  procedureStage: ProcedureStageId | null;
  fileSession: LeaseFileSessionState;
  setSelectedFileId: (id: string | null) => void;
  setPurposeOverride: (purpose: LeaseFilePurpose | null) => void;
  setAccessChecked: (itemId: string, checked: boolean) => void;
  setIncludeChecked: (itemId: string, checked: boolean) => void;
  setDsRecommendation: (value: DsRecommendation) => void;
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

function readStoredFileId(catalog: MockLeaseFileRecord[]): string | null {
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
  record: MockLeaseFileRecord,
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
  const [leaseFiles, setLeaseFiles] =
    useState<MockLeaseFileRecord[]>(MOCK_LEASE_FILES);
  const [selectedFileId, setSelectedFileIdState] = useState<string | null>(null);
  const [purposeOverride, setPurposeOverrideState] =
    useState<LeaseFilePurpose | null>(null);
  const [fileSession, setFileSession] = useState<LeaseFileSessionState>({
    accessChecked: {},
    includeChecked: defaultIncludeChecked(),
    dsRecommendation: "",
    intakeStepDone: false,
    clearanceStepDone: false,
  });
  const [hydrated, setHydrated] = useState(false);
  const [catalogVersion, setCatalogVersion] = useState(0);
  const saveTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const sessionRef = useRef(fileSession);
  sessionRef.current = fileSession;

  const mergeRecord = useCallback((record: MockLeaseFileRecord) => {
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
        setFileSession(workflowToSessionState(workflow));
      } catch {
        writeFileSession(fileId, session);
      }
    },
    [apiPersistence, purposeOverride],
  );

  const scheduleWorkflowSave = useCallback(
    (fileId: string, session: LeaseFileSessionState) => {
      if (!apiPersistence) {
        writeFileSession(fileId, session);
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
        setLeaseFiles(MOCK_LEASE_FILES);
        return;
      }
      try {
        const summaries = await searchLeaseFiles(query);
        setLeaseFiles(summaries.map(mapSummaryToPartialRecord));
      } catch {
        setLeaseFiles(MOCK_LEASE_FILES);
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
      }
      if (enabled) {
        try {
          const summaries = await searchLeaseFiles({});
          if (!cancelled) {
            setLeaseFiles(summaries.map(mapSummaryToPartialRecord));
          }
        } catch {
          if (!cancelled) {
            setLeaseFiles(MOCK_LEASE_FILES);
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
    return (
      leaseFiles.find((f) => f.id === selectedFileId) ??
      getLeaseFileById(selectedFileId) ??
      null
    );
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
      purpose,
      procedureStage,
      fileSession,
      setSelectedFileId,
      setPurposeOverride,
      setAccessChecked,
      setIncludeChecked,
      setDsRecommendation,
      completeIntakeAndContinue,
      completeClearanceAndContinue,
      isStepComplete,
      intakeEssentialsComplete,
      refreshLeaseFiles,
    }),
    [
      selectedFileId,
      selectedRecord,
      leaseFiles,
      apiPersistence,
      purpose,
      procedureStage,
      fileSession,
      setSelectedFileId,
      setPurposeOverride,
      setAccessChecked,
      setIncludeChecked,
      setDsRecommendation,
      completeIntakeAndContinue,
      completeClearanceAndContinue,
      isStepComplete,
      intakeEssentialsComplete,
      refreshLeaseFiles,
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