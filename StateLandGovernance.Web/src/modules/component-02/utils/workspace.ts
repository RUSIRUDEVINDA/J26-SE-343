export const WORKSPACE_ID_KEY = "component-02-workspace-id";
const WORKSPACE_VERSION = 1;

export type SavedDocument<P extends string = string, F = Record<string, string>> = {
  kind: string; fileName: string; ocrProvider: P; pagesRead: number; totalPages: number; isComplete: boolean; fields: F;
};

/** Only this random ID is kept in the browser. The financial values are saved through the API. */
export function workspaceId(storage: Pick<Storage, "getItem" | "setItem">, create: () => string): string {
  const existing = storage.getItem(WORKSPACE_ID_KEY);
  if (existing) return existing;
  const id = create();
  storage.setItem(WORKSPACE_ID_KEY, id);
  return id;
}

/**
 * Original files, OCR text and tables are deliberately not saved. If extraction is unfinished, the
 * documents are left out too, so a reload cannot make partial evidence look complete.
 */
export function toSavedWorkspace<S extends { confirmed: boolean; assessment: unknown }, P extends string, F>(
  state: S, documents: SavedDocument<P, F>[], completeEvidence: boolean) {
  return {
    ...state, version: WORKSPACE_VERSION,
    confirmed: completeEvidence && state.confirmed,
    assessment: completeEvidence ? state.assessment as S["assessment"] : null,
    documents: completeEvidence ? documents.map(({ kind, fileName, ocrProvider, pagesRead, totalPages, isComplete, fields }) =>
      ({ kind, fileName, ocrProvider, pagesRead, totalPages, isComplete, fields })) : [],
  };
}

export function readSavedWorkspace<T>(value: unknown): T | null {
  if (value === undefined || value === null) return null;
  if (typeof value !== "object" || (value as { version?: unknown }).version !== WORKSPACE_VERSION)
    throw new Error("Your saved work uses a format this version cannot read.");
  return value as T;
}
