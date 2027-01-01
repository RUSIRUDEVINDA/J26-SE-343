"use client";

import { useRouter } from "next/navigation";
import type { ReactNode } from "react";
import { Button } from "@/shared/components/Button";
import { ActiveLeaseFileBar } from "./ActiveLeaseFileBar";
import { WorkflowContinueBar } from "./WorkflowContinueBar";
import { useLeaseFileWorkspace } from "../context/LeaseFileWorkspaceContext";
import type { AgencyClearanceRow } from "../data/leaseProcedure";
import { nextWorkflowStep } from "../data/leaseWorkflow";
import styles from "./AgencyClearanceView.module.css";

export function AgencyClearanceView() {
  const router = useRouter();
  const {
    selectedRecord,
    fileSession,
    setDsRecommendation,
    completeClearanceAndContinue,
    isStepComplete,
  } = useLeaseFileWorkspace();

  const dsRecommendation = fileSession.dsRecommendation;

  const snapshots = selectedRecord?.clearanceSnapshots;
  const dsRows = snapshots?.divisionalSecretariat ?? [];
  const plcRows = snapshots?.provincialLandCommissioner ?? [];
  const lcgdRows = snapshots?.landCommissionerGeneral ?? [];
  const otherRows = snapshots?.otherAgencies ?? [];

  const fileRef = selectedRecord
    ? `${selectedRecord.dsFileNo}/${selectedRecord.dsFileYear}`
    : null;

  const canContinueToProgress =
    dsRecommendation === "recommend" || dsRecommendation === "not";

  return (
    <div className={styles.shell}>
      <ActiveLeaseFileBar />

      {!selectedRecord ? (
        <p className={styles.mutedBanner}>
          Select a lease file on File search to view clearance records.
        </p>
      ) : !isStepComplete("required-documents") ? (
        <p className={styles.mutedBanner}>
          Complete and confirm required documents before recording agency
          clearance on this guided path.
        </p>
      ) : null}

      <AgencyPanel
        title="Divisional Secretariat"
        subtitle={fileRef ? `DS file ${fileRef}` : undefined}
        rows={dsRows}
        footer={
          <div className={styles.footerBlock}>
            <div className={styles.footerRow}>
              <span className={styles.approvalLabel}>DS recommendation</span>
              <div
                className={styles.radioGroup}
                role="radiogroup"
                aria-label="DS recommendation"
              >
                <label>
                  <input
                    type="radio"
                    name="ds-recommendation"
                    checked={dsRecommendation === "recommend"}
                    onChange={() => setDsRecommendation("recommend")}
                  />
                  Recommend
                </label>
                <label>
                  <input
                    type="radio"
                    name="ds-recommendation"
                    checked={dsRecommendation === "not"}
                    onChange={() => setDsRecommendation("not")}
                  />
                  Not recommended
                </label>
              </div>
            </div>
            {canContinueToProgress ? (
              <div className={styles.footerCta}>
                <Button
                  type="button"
                  variant="primary"
                  onClick={() => {
                    if (dsRecommendation === "recommend") {
                      completeClearanceAndContinue();
                    }
                    const next = nextWorkflowStep("agency-clearance");
                    if (next) {
                      router.push(next.href);
                    }
                  }}
                >
                  {dsRecommendation === "recommend"
                    ? "Continue to procedure progress"
                    : "View procedure progress"}
                </Button>
              </div>
            ) : null}
          </div>
        }
      />

      <AgencyPanel
        title="Provincial Land Commissioner (PLC)"
        subtitle="Preliminary approval / recommendation to LCGD"
        rows={plcRows}
        emptyMessage="No PLC action recorded yet on this sample file."
      />

      <AgencyPanel
        title="Land Commissioner General (LCGD)"
        subtitle="Long-term lease approval"
        rows={lcgdRows}
        emptyMessage="Awaiting LCGD decision or not yet forwarded."
      />

      <AgencyPanel
        title="Other agencies"
        subtitle="Line agency consents (UC/PS, CEA, survey, etc.)"
        rows={otherRows}
        emptyMessage="No line agency clearances on file yet."
      />

      <WorkflowContinueBar stepId="agency-clearance" />
    </div>
  );
}

function AgencyPanel({
  title,
  subtitle,
  rows,
  footer,
  emptyMessage,
}: {
  title: string;
  subtitle?: string;
  rows: AgencyClearanceRow[];
  footer?: ReactNode;
  emptyMessage?: string;
}) {
  return (
    <section className={styles.panel} aria-labelledby={`agency-${title}`}>
      <h2 id={`agency-${title}`} className={styles.panelTitle}>
        {title}
      </h2>
      {subtitle ? <p className={styles.panelSubtitle}>{subtitle}</p> : null}
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th scope="col">Reference</th>
              <th scope="col">Summary</th>
              <th scope="col">Attachment</th>
            </tr>
          </thead>
          <tbody>
            {rows.length === 0 ? (
              <tr>
                <td colSpan={3}>
                  <p className={styles.emptyCell}>
                    {emptyMessage ?? "No records."}
                  </p>
                </td>
              </tr>
            ) : (
              rows.map((row) => (
                <tr key={row.id}>
                  <td>{row.reference}</td>
                  <td>{row.summary}</td>
                  <td>
                    <button
                      type="button"
                      className={styles.attachButton}
                      title="Attach file (session preview only)"
                      onClick={() => {
                        /* preview */
                      }}
                    >
                      Attachment
                    </button>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
      {footer}
    </section>
  );
}