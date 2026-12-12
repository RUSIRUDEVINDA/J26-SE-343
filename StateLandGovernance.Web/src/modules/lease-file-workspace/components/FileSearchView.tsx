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
  type LeaseFilePurpose,
  type MockLeaseFileRecord,
} from "../data/mockLeaseFiles";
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

function matchesFilter(record: MockLeaseFileRecord, filters: Filters): boolean {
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
    refreshLeaseFiles,
  } = useLeaseFileWorkspace();

  const [draftFilters, setDraftFilters] = useState<Filters>(emptyFilters);
  const [appliedFilters, setAppliedFilters] = useState<Filters>(emptyFilters);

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

  const stageLabel = procedureStage
    ? getProcedureStageLabel(procedureStage)
    : selected
      ? getProcedureStageLabel(selected.procedureStage)
      : "—";

  return (
    <div className={styles.shell}>
      <p className={styles.previewNote} role="status">
        Sample lease files aligned with published Divisional Secretariat and LCGD
        long-term lease checklists.
        {apiPersistence
          ? " File and workflow data are saved on the server for this actor session."
          : " Selection is kept in this browser session only when the API is unavailable."}{" "}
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
                }}
              >
                Clear
              </Button>
              <Button type="submit" variant="primary">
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
                      <p className={styles.muted}>No records match the filter.</p>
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

      <section className={styles.detailCard} aria-labelledby="file-detail-title">
        <h2 id="file-detail-title" className={styles.cardTitle}>
          File detail
        </h2>
        {!selected ? (
          <p className={styles.muted}>Select a row from the listing.</p>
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
                  mock record purpose remains {selected.purpose}.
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