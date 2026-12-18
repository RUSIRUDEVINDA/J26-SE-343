"use client";

import { useEffect, useRef } from "react";
import { Button } from "@/shared/components/Button";
import type { RegisterCaseIntakeResponse } from "@/modules/workflow-governance/types/caseManagement";
import { applicantTrackingHref, shouldCloseSubmissionModal, submissionFocusTarget, submissionProcessingStage, type SubmissionModalState } from "@/modules/workflow-governance/services/applicantSubmission";
import styles from "./ApplicantSubmissionModal.module.css";

type Props = {
  state: SubmissionModalState;
  result: RegisterCaseIntakeResponse | null;
  onTryAgain: () => void;
  onClose: () => void;
};

const FOCUSABLE = "a[href], button:not([disabled]), [tabindex]:not([tabindex='-1'])";

export function ApplicantSubmissionModal({ state, result, onTryAgain, onClose }: Props) {
  const dialogRef = useRef<HTMLElement>(null);
  const stateRef = useRef(state);
  const onCloseRef = useRef(onClose);
  stateRef.current = state;
  onCloseRef.current = onClose;

  useEffect(() => {
    const dialog = dialogRef.current;
    const returnFocusTo = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    dialog?.focus();

    function handleKeyDown(event: KeyboardEvent) {
      const container = dialogRef.current;
      if (!container) return;

      if (event.key === "Escape") {
        event.preventDefault();
        if (shouldCloseSubmissionModal(event.key, stateRef.current)) onCloseRef.current();
        return;
      }

      if (event.key !== "Tab") return;
      const focusable = Array.from(container.querySelectorAll<HTMLElement>(FOCUSABLE));
      if (!focusable.length) {
        event.preventDefault();
        container.focus();
        return;
      }
      const target = submissionFocusTarget(focusable.length, focusable.indexOf(document.activeElement as HTMLElement), event.shiftKey);
      if (target !== null) {
        event.preventDefault();
        focusable[target].focus();
      }
    }

    document.addEventListener("keydown", handleKeyDown);
    return () => {
      document.removeEventListener("keydown", handleKeyDown);
      if (returnFocusTo?.isConnected) returnFocusTo.focus();
    };
  }, []);

  const trackingHref = result ? applicantTrackingHref(result.applicationReference) : "/workflow-governance/applicant/cases";

  return (
    <div className={styles.backdrop}>
      <section
        ref={dialogRef}
        className={styles.dialog}
        role="dialog"
        aria-modal="true"
        aria-labelledby="submission-modal-title"
        aria-describedby="submission-modal-description"
        aria-busy={state === "processing"}
        tabIndex={-1}
      >
        {state === "processing" ? (
          <>
            <p className={styles.eyebrow}>Application submission</p>
            <h2 id="submission-modal-title">Processing your proposal</h2>
            <p id="submission-modal-description" className={styles.description}>
              We’re extracting information from your document and preparing your application.
            </p>
            <p className={styles.keepOpen}>This may take about a minute. Please keep this window open while we process your proposal.</p>
            <div className={styles.activeStage} role="status" aria-live="polite">
              <span className={styles.spinner} aria-hidden="true" />
              <div>
                <strong>{submissionProcessingStage.label}</strong>
                <p>{submissionProcessingStage.description}</p>
              </div>
            </div>
          </>
        ) : state === "success" ? (
          <>
            <span className={`${styles.resultIcon} ${styles.successIcon}`} aria-hidden="true">✓</span>
            <h2 id="submission-modal-title">Application submitted successfully</h2>
            <p id="submission-modal-description" className={styles.description}>
              Your proposal has been processed and your application is ready to track.
            </p>
            {result?.applicationReference && (
              <p className={styles.reference}><span>Application reference</span><strong>{result.applicationReference}</strong></p>
            )}
            <div className={styles.actions}>
              <Button href={trackingHref} variant="primary">View Application</Button>
              <Button href="/workflow-governance/applicant/cases" variant="secondary">Back to My Applications</Button>
            </div>
          </>
        ) : state === "partial" ? (
          <>
            <span className={`${styles.resultIcon} ${styles.warningIcon}`} aria-hidden="true">!</span>
            <h2 id="submission-modal-title">Your application was received</h2>
            <p id="submission-modal-description" className={styles.description}>
              Your application and proposal are saved, but proposal processing has not finished. Track your application for updates. Please don’t submit it again.
            </p>
            {result?.applicationReference && (
              <p className={styles.reference}><span>Application reference</span><strong>{result.applicationReference}</strong></p>
            )}
            <div className={styles.actions}>
              <Button href={trackingHref} variant="primary">View Application</Button>
              <Button href="/workflow-governance/applicant/cases" variant="secondary">Back to My Applications</Button>
            </div>
          </>
        ) : (
          <>
            <span className={`${styles.resultIcon} ${styles.errorIcon}`} aria-hidden="true">!</span>
            <h2 id="submission-modal-title">We couldn’t submit your application</h2>
            <p id="submission-modal-description" className={styles.description}>
              Your proposal could not be processed. Please try again. If this application was already received, its reference will appear under My Applications.
            </p>
            <div className={styles.actions}>
              <Button variant="primary" onClick={onTryAgain}>Try Again</Button>
              <Button variant="secondary" onClick={onClose}>Close</Button>
            </div>
          </>
        )}
      </section>
    </div>
  );
}
