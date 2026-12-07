"use client";

import { useMemo } from "react";
import { ActiveLeaseFileBar } from "./ActiveLeaseFileBar";
import { WorkflowContinueBar } from "./WorkflowContinueBar";
import { useLeaseFileWorkspace } from "../context/LeaseFileWorkspaceContext";
import {
  getProcedureStageIndex,
  getVisibleProcedureStages,
} from "../data/leaseProcedure";
import styles from "./ProcedureProgressView.module.css";

export function ProcedureProgressView() {
  const { selectedRecord, purpose, procedureStage } = useLeaseFileWorkspace();

  const visibleStages = useMemo(
    () =>
      getVisibleProcedureStages({
        purpose,
        requiresMinisterApproval: selectedRecord?.requiresMinisterApproval,
      }),
    [purpose, selectedRecord?.requiresMinisterApproval],
  );

  const currentIndex = procedureStage
    ? getProcedureStageIndex(procedureStage, visibleStages)
    : -1;

  return (
    <div className={styles.shell}>
      <ActiveLeaseFileBar />

      <section className={styles.intro} aria-labelledby="procedure-intro-title">
        <h2 id="procedure-intro-title" className={styles.introTitle}>
          Long-term state land lease route
        </h2>
        <p className={styles.introText}>
          This timeline mirrors the administrative path described on Divisional
          Secretariat land services pages and Land Commissioner General guidance:
          DS intake and verification, line agency consents, DS recommendation,
          District Secretariat, Provincial Land Commissioner, Land Commissioner
          General approval, and lease instrument issue. Residential applicants may
          need to qualify through the Land Kachchary before allocation proceeds.
        </p>
        <p className={styles.disclaimer}>
          Operational preview only — not legal advice. Confirm requirements with
          the relevant DS and current circulars.
        </p>
      </section>

      {!selectedRecord ? (
        <p className={styles.empty}>Select a file on File search to see its stage.</p>
      ) : (
        <ol className={styles.stepper} aria-label="Procedure stages">
          {visibleStages.map((stage, index) => {
            const isCurrent = index === currentIndex;
            const isComplete = currentIndex >= 0 && index < currentIndex;
            const isFuture = currentIndex >= 0 && index > currentIndex;
            let stateClass = styles.stepPending;
            if (isComplete) {
              stateClass = styles.stepComplete;
            } else if (isCurrent) {
              stateClass = styles.stepCurrent;
            } else if (isFuture) {
              stateClass = styles.stepFuture;
            }

            return (
              <li
                key={stage.id}
                className={`${styles.step} ${stateClass}`}
                aria-current={isCurrent ? "step" : undefined}
              >
                <span className={styles.marker} aria-hidden>
                  {isComplete ? "✓" : index + 1}
                </span>
                <div className={styles.stepBody}>
                  <h3 className={styles.stepTitle}>{stage.label}</h3>
                  <p className={styles.stepDesc}>{stage.description}</p>
                  {stage.residentialOnly ? (
                    <span className={styles.tag}>Residential</span>
                  ) : null}
                  {stage.conditionalMinister ? (
                    <span className={styles.tag}>Large extent / ministry route</span>
                  ) : null}
                </div>
              </li>
            );
          })}
        </ol>
      )}

      <WorkflowContinueBar stepId="procedure-progress" />
    </div>
  );
}