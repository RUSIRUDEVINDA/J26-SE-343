"use client";

import { useEffect, useMemo, useState } from "react";
import { Button } from "@/shared/components/Button";
import { useLeaseFileWorkspace } from "../context/LeaseFileWorkspaceContext";
import {
  getLegalBasisLabel,
  getProcedureStageLabel,
} from "../data/leaseProcedure";
import {
  DISTRICT_OPTIONS,
  DS_OPTIONS,
  LEASE_FILE_PURPOSES,
  type CreateLeaseFileInput,
  type LeaseFilePurpose,
  type LeaseFileRecord,
} from "../data/leaseFileTypes";
import { WorkflowContinueBar } from "./WorkflowContinueBar";
import styles from "./FileSearchView.module.css";

type Filters = {
  id: string;
  name: string;
  leadFile: string;
  district: string;
  ds: string;
};

const emptyFilters = (): Filters => ({
  id: "",
  name: "",
  leadFile: "",
  district: "",
  ds: "",
});

function emptyCreateForm(): CreateLeaseFileInput {
  const year = String(new Date().getUTCFullYear());
  return {
    name: "",
    leadFileNo: "",
    district: DISTRICT_OPTIONS[0],
    divisionalSecretariat: DS_OPTIONS[DISTRICT_OPTIONS[0]][0] ?? "",
    gnDivision: "",
    idNo: "",
    dsFileNo: "",
    dsFileYear: year,
    provFileNo: "",
    provFileYear: year,
    leadFileNoDetail: "",
    leadFileYear: year,
    purpose: "Residential",
    requiresMinisterApproval: false,
    kachcharyQualified: true,
  };
}

function matchesFilter(record: LeaseFileRecord, filters: Filters): boolean {
  const id = filters.id.trim().toLowerCase();
  const name = filters.name.trim().toLowerCase();
  const lead = filters.leadFile.trim().toLowerCase();
  if (id && !record.id.toLowerCase().includes(id)) {
    return false;
  }
  if (name && !record.name.toLowerCase().includes(name)) {
    return false;
  }
  if (lead && !record.leadFileNo.toLowerCase().includes(lead)) {
    return false;
  }
  if (filters.district && record.district !== filters.district) {
    return false;
  }
  if (filters.ds && record.divisionalSecretariat !== filters.ds) {
    return false;
  }
  return true;
}

export function FileSearchView() {
  const {
    selectedFileId,
    setSelectedFileId,
    purpose,
    setPurposeOverride,
    procedureStage,
    leaseFiles,
    apiPersistence,
    apiReachable,
    refreshLeaseFiles,
    createLeaseFileRecord,
  } = useLeaseFileWorkspace();

  const [draftFilters, setDraftFilters] = useState<Filters>(emptyFilters);
  const [appliedFilters, setAppliedFilters] = useState<Filters>(emptyFilters);
  const [createOpen, setCreateOpen] = useState(false);
  const [createForm, setCreateForm] = useState<CreateLeaseFileInput>(emptyCreateForm);
  const [createError, setCreateError] = useState<string | null>(null);
  const [createBusy, setCreateBusy] = useState(false);

  const results = useMemo(() => {
    if (apiPersistence) {
      return leaseFiles;
    }
    return leaseFiles.filter((row) => matchesFilter(row, appliedFilters));
  }, [apiPersistence, leaseFiles, appliedFilters]);

  const selected = useMemo(
    () => results.find((row) => row.id === selectedFileId) ?? results[0] ?? null,
    [results, selectedFileId],
  );

  useEffect(() => {
    if (selected && selectedFileId !== selected.id) {
      setSelectedFileId(selected.id);
    }
  }, [selected, selectedFileId, setSelectedFileId]);

  const dsChoices =
    draftFilters.district && DS_OPTIONS[draftFilters.district]
      ? DS_OPTIONS[draftFilters.district]
      : [];

  const createDsChoices = DS_OPTIONS[createForm.district] ?? [];

  const stageLabel = procedureStage
    ? getProcedureStageLabel(procedureStage)
    : selected
      ? getProcedureStageLabel(selected.procedureStage)
      : "—";

  const emptyListingMessage =
    !apiPersistence || !apiReachable
      ? "Start the API and refresh to load lease files from the database."
      : results.length === 0
        ? "No lease files yet. Use Create lease file below to open the first file."
        : "No records match the filter.";

  return (
    <div className={styles.shell}>
      <p className={styles.previewNote} role="status">
        Search and open lease files stored in PostgreSQL for this workspace.
        {apiPersistence && apiReachable
          ? " File metadata, workflow, and checklist attachments are saved on the server for this actor session."
          : " Connect the API (development: X-Lease-File-Workspace-Actor header) to create files and persist data."}{" "}
        Not legal advice.
      </p>

      <div className={styles.topRow}>
        <section className={styles.searchCard} aria-labelledby="file-search-filters">
          <h2 id="file-search-filters" className={styles.cardTitle}>
            Search
          </h2>
          <form
            className={styles.searchGrid}
            onSubmit={(event) => {
              event.preventDefault();
              const next = { ...draftFilters };
              setAppliedFilters(next);
              void refreshLeaseFiles({
                id: next.id,
                name: next.name,
                leadFile: next.leadFile,
                district: next.district,
                ds: next.ds,
              });
            }}
          >
            <div className={styles.field}>
              <label htmlFor="filter-id">ID</label>
              <input
                id="filter-id"
                className={styles.input}
                value={draftFilters.id}
                onChange={(e) =>
                  setDraftFilters((f) => ({ ...f, id: e.target.value }))
                }
              />
            </div>
            <div className={styles.field}>
              <label htmlFor="filter-name">Name</label>
              <input
                id="filter-name"
                className={styles.input}
                value={draftFilters.name}
                onChange={(e) =>
                  setDraftFilters((f) => ({ ...f, name: e.target.value }))
                }
              />
            </div>
            <div className={styles.field}>
              <label htmlFor="filter-lead">Lead file</label>
              <input
                id="filter-lead"
                className={styles.input}
                value={draftFilters.leadFile}
                onChange={(e) =>
                  setDraftFilters((f) => ({ ...f, leadFile: e.target.value }))
                }
              />
            </div>
            <div className={styles.field}>
              <label htmlFor="filter-district">District</label>
              <select
                id="filter-district"
                className={styles.select}
                value={draftFilters.district}
                onChange={(e) =>
                  setDraftFilters((f) => ({
                    ...f,
                    district: e.target.value,
                    ds: "",
                  }))
                }
              >
                <option value="">All districts</option>
                {DISTRICT_OPTIONS.map((d) => (
                  <option key={d} value={d}>
                    {d}
                  </option>
                ))}
              </select>
            </div>
            <div className={styles.field}>
              <label htmlFor="filter-ds">DS</label>
              <select
                id="filter-ds"
                className={styles.select}
                value={draftFilters.ds}
                disabled={!draftFilters.district}
                onChange={(e) =>
                  setDraftFilters((f) => ({ ...f, ds: e.target.value }))
                }
              >
                <option value="">All DS divisions</option>
                {dsChoices.map((d) => (
                  <option key={d} value={d}>
                    {d}
                  </option>
                ))}
              </select>
            </div>
            <div className={styles.searchActions}>
              <Button
                type="button"
                variant="secondary"
                onClick={() => {
                  const cleared = emptyFilters();
                  setDraftFilters(cleared);
                  setAppliedFilters(cleared);
                  void refreshLeaseFiles({});
                }}
              >
                Clear
              </Button>
              <Button type="submit" variant="primary" disabled={!apiPersistence}>
                Search
              </Button>
            </div>
          </form>
        </section>

        <section className={styles.tableCard} aria-labelledby="file-search-results">
          <h2 id="file-search-results" className={styles.cardTitle}>
            Listing ({results.length})
          </h2>
          <div className={styles.tableWrap}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th scope="col">ID</th>
                  <th scope="col">Name</th>
                  <th scope="col">Lead file</th>
                  <th scope="col">District</th>
                  <th scope="col">DS</th>
                  <th scope="col">Purpose</th>
                  <th scope="col">Procedure stage</th>
                </tr>
              </thead>
              <tbody>
                {results.length === 0 ? (
                  <tr>
                    <td colSpan={7}>
                      <p className={styles.muted}>{emptyListingMessage}</p>
                    </td>
                  </tr>
                ) : (
                  results.map((row) => (
                    <tr
                      key={row.id}
                      className={
                        selected?.id === row.id ? styles.rowSelected : undefined
                      }
                    >
                      <td>
                        <button
                          type="button"
                          className={styles.rowButton}
                          onClick={() => {
                            setSelectedFileId(row.id);
                            setPurposeOverride(null);
                          }}
                        >
                          {row.id}
                        </button>
                      </td>
                      <td>{row.name}</td>
                      <td>{row.leadFileNo}</td>
                      <td>{row.district}</td>
                      <td>{row.divisionalSecretariat}</td>
                      <td>{row.purpose}</td>
                      <td>{getProcedureStageLabel(row.procedureStage)}</td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </section>
      </div>

      <section
        className={styles.detailCard}
        aria-labelledby="create-lease-file-title"
      >
        <div className={styles.createHeader}>
          <h2 id="create-lease-file-title" className={styles.cardTitle}>
            Create lease file
          </h2>
          <Button
            type="button"
            variant="secondary"
            onClick={() => setCreateOpen((open) => !open)}
            disabled={!apiPersistence}
          >
            {createOpen ? "Hide form" : "Show form"}
          </Button>
        </div>
        {createOpen ? (
          <form
            className={styles.detailGrid}
            onSubmit={async (event) => {
              event.preventDefault();
              setCreateError(null);
              setCreateBusy(true);
              const record = await createLeaseFileRecord(createForm);
              setCreateBusy(false);
              if (!record) {
                setCreateError(
                  "Could not create the file. Check required fields and that the API is running.",
                );
                return;
              }
              setPurposeOverride(null);
              setCreateForm(emptyCreateForm());
              setCreateOpen(false);
            }}
          >
            <div className={`${styles.field} ${styles.span2}`}>
              <label htmlFor="create-name">Applicant / entity name</label>
              <input
                id="create-name"
                className={styles.input}
                required
                value={createForm.name}
                onChange={(e) =>
                  setCreateForm((f) => ({ ...f, name: e.target.value }))
                }
              />
            </div>
            <div className={styles.field}>
              <label htmlFor="create-id-no">NIC / BRN</label>
              <input
                id="create-id-no"
                className={styles.input}
                required
                value={createForm.idNo}
                onChange={(e) =>
                  setCreateForm((f) => ({ ...f, idNo: e.target.value }))
                }
              />
            </div>
            <div className={styles.field}>
              <label htmlFor="create-lead">Lead file (display)</label>
              <input
                id="create-lead"
                className={styles.input}
                required
                value={createForm.leadFileNo}
                onChange={(e) =>
                  setCreateForm((f) => ({ ...f, leadFileNo: e.target.value }))
                }
              />
            </div>
            <div className={styles.field}>
              <label htmlFor="create-district">District</label>
              <select
                id="create-district"
                className={styles.select}
                required
                value={createForm.district}
                onChange={(e) => {
                  const district = e.target.value;
                  setCreateForm((f) => ({
                    ...f,
                    district,
                    divisionalSecretariat: DS_OPTIONS[district]?.[0] ?? "",
                  }));
                }}
              >
                {DISTRICT_OPTIONS.map((d) => (
                  <option key={d} value={d}>
                    {d}
                  </option>
                ))}
              </select>
            </div>
            <div className={styles.field}>
              <label htmlFor="create-ds">Divisional Secretariat</label>
              <select
                id="create-ds"
                className={styles.select}
                required
                value={createForm.divisionalSecretariat}
                onChange={(e) =>
                  setCreateForm((f) => ({
                    ...f,
                    divisionalSecretariat: e.target.value,
                  }))
                }
              >
                {createDsChoices.map((d) => (
                  <option key={d} value={d}>
                    {d}
                  </option>
                ))}
              </select>
            </div>
            <div className={styles.field}>
              <label htmlFor="create-gn">GN division</label>
              <input
                id="create-gn"
                className={styles.input}
                required
                value={createForm.gnDivision}
                onChange={(e) =>
                  setCreateForm((f) => ({ ...f, gnDivision: e.target.value }))
                }
              />
            </div>
            <div className={styles.field}>
              <label>DS file no / year</label>
              <div className={styles.pairRow}>
                <input
                  className={styles.input}
                  required
                  aria-label="DS file number"
                  value={createForm.dsFileNo}
                  onChange={(e) =>
                    setCreateForm((f) => ({ ...f, dsFileNo: e.target.value }))
                  }
                />
                <input
                  className={styles.input}
                  required
                  aria-label="DS file year"
                  value={createForm.dsFileYear}
                  onChange={(e) =>
                    setCreateForm((f) => ({ ...f, dsFileYear: e.target.value }))
                  }
                />
              </div>
            </div>
            <div className={styles.field}>
              <label>Prov. file no / year</label>
              <div className={styles.pairRow}>
                <input
                  className={styles.input}
                  required
                  aria-label="Provincial file number"
                  value={createForm.provFileNo}
                  onChange={(e) =>
                    setCreateForm((f) => ({ ...f, provFileNo: e.target.value }))
                  }
                />
                <input
                  className={styles.input}
                  required
                  aria-label="Provincial file year"
                  value={createForm.provFileYear}
                  onChange={(e) =>
                    setCreateForm((f) => ({
                      ...f,
                      provFileYear: e.target.value,
                    }))
                  }
                />
              </div>
            </div>
            <div className={styles.field}>
              <label>Lead file no / year</label>
              <div className={styles.pairRow}>
                <input
                  className={styles.input}
                  required
                  aria-label="Lead file number detail"
                  value={createForm.leadFileNoDetail}
                  onChange={(e) =>
                    setCreateForm((f) => ({
                      ...f,
                      leadFileNoDetail: e.target.value,
                    }))
                  }
                />
                <input
                  className={styles.input}
                  required
                  aria-label="Lead file year"
                  value={createForm.leadFileYear}
                  onChange={(e) =>
                    setCreateForm((f) => ({
                      ...f,
                      leadFileYear: e.target.value,
                    }))
                  }
                />
              </div>
            </div>
            <div className={styles.field}>
              <label htmlFor="create-purpose">Purpose</label>
              <select
                id="create-purpose"
                className={styles.select}
                value={createForm.purpose}
                onChange={(e) =>
                  setCreateForm((f) => ({
                    ...f,
                    purpose: e.target.value as LeaseFilePurpose,
                  }))
                }
              >
                {LEASE_FILE_PURPOSES.map((p) => (
                  <option key={p} value={p}>
                    {p}
                  </option>
                ))}
              </select>
            </div>
            <div className={styles.field}>
              <label className={styles.checkLabelInline}>
                <input
                  type="checkbox"
                  checked={createForm.requiresMinisterApproval}
                  onChange={(e) =>
                    setCreateForm((f) => ({
                      ...f,
                      requiresMinisterApproval: e.target.checked,
                    }))
                  }
                />
                Requires minister approval
              </label>
            </div>
            <div className={`${styles.field} ${styles.span2}`}>
              <label className={styles.checkLabelInline}>
                <input
                  type="checkbox"
                  checked={createForm.kachcharyQualified !== false}
                  onChange={(e) =>
                    setCreateForm((f) => ({
                      ...f,
                      kachcharyQualified: e.target.checked,
                    }))
                  }
                />
                Land Kachchary qualified (residential)
              </label>
            </div>
            {createError ? (
              <p className={styles.createError} role="alert">
                {createError}
              </p>
            ) : null}
            <div className={`${styles.searchActions} ${styles.span2}`}>
              <Button type="submit" variant="primary" disabled={createBusy}>
                {createBusy ? "Creating…" : "Create lease file"}
              </Button>
            </div>
          </form>
        ) : (
          <p className={styles.muted}>
            {apiPersistence
              ? "Open the form to register a new lease file in the workspace database."
              : "API persistence is off — start the backend to create files."}
          </p>
        )}
      </section>

      <section className={styles.detailCard} aria-labelledby="file-detail-title">
        <h2 id="file-detail-title" className={styles.cardTitle}>
          File detail
        </h2>
        {!selected ? (
          <p className={styles.muted}>
            Select a row from the listing or create a lease file.
          </p>
        ) : (
          <>
            <p className={styles.legalBasis}>
              <strong>Legal basis:</strong> {getLegalBasisLabel(purpose)}
            </p>
            <p className={styles.legalBasis}>
              <strong>Current stage:</strong> {stageLabel}
              {selected.kachcharyQualified === false &&
              selected.purpose === "Residential" ? (
                <span className={styles.warn}>
                  {" "}
                  — Land Kachchary qualification pending
                </span>
              ) : null}
            </p>
            <div className={styles.detailGrid}>
              <div className={styles.field}>
                <label htmlFor="detail-id">ID no</label>
                <input
                  id="detail-id"
                  className={styles.input}
                  readOnly
                  value={selected.idNo}
                />
              </div>
              <div className={styles.field}>
                <label>DS file no</label>
                <div className={styles.pairRow}>
                  <input
                    className={styles.input}
                    readOnly
                    value={selected.dsFileNo}
                    aria-label="DS file number"
                  />
                  <input
                    className={styles.input}
                    readOnly
                    value={selected.dsFileYear}
                    aria-label="DS file year"
                  />
                </div>
              </div>
              <div className={styles.field}>
                <label>Prov. file no</label>
                <div className={styles.pairRow}>
                  <input
                    className={styles.input}
                    readOnly
                    value={selected.provFileNo}
                    aria-label="Provincial file number"
                  />
                  <input
                    className={styles.input}
                    readOnly
                    value={selected.provFileYear}
                    aria-label="Provincial file year"
                  />
                </div>
              </div>
              <div className={styles.field}>
                <label>Lead file no</label>
                <div className={styles.pairRow}>
                  <input
                    className={styles.input}
                    readOnly
                    value={selected.leadFileNoDetail}
                    aria-label="Lead file number"
                  />
                  <input
                    className={styles.input}
                    readOnly
                    value={selected.leadFileYear}
                    aria-label="Lead file year"
                  />
                </div>
              </div>
              <div className={`${styles.field} ${styles.span2}`}>
                <label htmlFor="detail-purpose">Purpose</label>
                <select
                  id="detail-purpose"
                  className={styles.select}
                  value={purpose}
                  onChange={(e) =>
                    setPurposeOverride(e.target.value as LeaseFilePurpose)
                  }
                >
                  {LEASE_FILE_PURPOSES.map((p) => (
                    <option key={p} value={p}>
                      {p}
                    </option>
                  ))}
                </select>
                <p className={styles.mutedSmall}>
                  Changing purpose updates required documents for this session;
                  stored file purpose remains {selected.purpose}.
                </p>
              </div>
            </div>
          </>
        )}
      </section>

      <WorkflowContinueBar stepId="file-search" />
    </div>
  );
}