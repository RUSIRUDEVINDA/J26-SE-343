"use client";

import Link from "next/link";
import { LEASE_FILE_WORKSPACE_BASE } from "@/shared/constants/navigation";
import { useLeaseFileWorkspace } from "../context/LeaseFileWorkspaceContext";
import { getLegalBasisLabel, getProcedureStageLabel } from "../data/leaseProcedure";
import styles from "./ActiveLeaseFileBar.module.css";

export function ActiveLeaseFileBar() {
  const { selectedRecord, purpose, procedureStage } = useLeaseFileWorkspace();

  if (!selectedRecord) {
    return (
      <p className={styles.empty} role="status">
        No active file. Select a record on{" "}
        <Link href={`${LEASE_FILE_WORKSPACE_BASE}/file-search`}>File search</Link>.
      </p>
    );
  }

  return (
    <div className={styles.bar} aria-label="Active lease file">
      <div className={styles.row}>
        <span className={styles.label}>Active file</span>
        <strong>{selectedRecord.id}</strong>
        <span className={styles.sep}>—</span>
        <span>{selectedRecord.name}</span>
      </div>
      <div className={styles.rowMuted}>
        <span>Purpose: {purpose}</span>
        <span className={styles.dot}>·</span>
        <span>{getLegalBasisLabel(purpose)}</span>
        {procedureStage ? (
          <>
            <span className={styles.dot}>·</span>
            <span>Stage: {getProcedureStageLabel(procedureStage)}</span>
          </>
        ) : null}
      </div>
    </div>
  );
}