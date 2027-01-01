"use client";

import { useRouter } from "next/navigation";
import { Button } from "@/shared/components/Button";
import {
  LEASE_WORKFLOW_STEPS,
  nextWorkflowStep,
  prevWorkflowStep,
  type LeaseWorkflowStepId,
} from "../data/leaseWorkflow";
import { useLeaseFileWorkspace } from "../context/LeaseFileWorkspaceContext";
import styles from "./WorkflowContinueBar.module.css";

type WorkflowContinueBarProps = {
  stepId: LeaseWorkflowStepId;
};

export function WorkflowContinueBar({ stepId }: WorkflowContinueBarProps) {
  const router = useRouter();
  const {
    selectedRecord,
    intakeEssentialsComplete,
    fileSession,
    completeIntakeAndContinue,
    completeClearanceAndContinue,
    isStepComplete,
  } = useLeaseFileWorkspace();

  const next = nextWorkflowStep(stepId);
  const prev = prevWorkflowStep(stepId);

  if (!selectedRecord) {
    return (
      <div className={styles.bar} role="status">
        <p className={styles.message}>
          Select a lease file on File search to start the workflow.
        </p>
        <Button href={LEASE_WORKFLOW_STEPS[0].href} variant="primary">
          Go to file search
        </Button>
      </div>
    );
  }

  let message = "";
  let primaryLabel = "";
  let primaryDisabled = true;
  let onPrimary: (() => void) | undefined;

  switch (stepId) {
    case "file-search":
      message = `File ${selectedRecord.id} selected. Continue to verify required documents on the DS checklist.`;
      primaryLabel = "Continue to required documents";
      primaryDisabled = false;
      onPrimary = () => next && router.push(next.href);
      break;
    case "required-documents":
      if (isStepComplete("required-documents")) {
        message =
          "Intake confirmed for this session. Review agency clearances or open procedure progress.";
        primaryLabel = "Continue to agency clearance";
        primaryDisabled = false;
        onPrimary = () =>
          router.push(
            LEASE_WORKFLOW_STEPS.find((s) => s.id === "agency-clearance")!.href,
          );
      } else if (intakeEssentialsComplete) {
        message =
          "All essential documents are marked. Confirm intake and proceed to agency clearance.";
        primaryLabel = "Confirm intake → agency clearance";
        primaryDisabled = false;
        onPrimary = () => {
          if (completeIntakeAndContinue() && next) {
            router.push(next.href);
          }
        };
      } else {
        message =
          "Mark every essential intake document on the checklist, then you can continue to agency clearance.";
        primaryLabel = "Confirm intake → agency clearance";
        primaryDisabled = true;
      }
      break;
    case "agency-clearance":
      if (isStepComplete("agency-clearance")) {
        message = "Clearance step recorded. View the full procedure timeline.";
        primaryLabel = "Open procedure progress";
        primaryDisabled = false;
        onPrimary = () =>
          router.push(
            LEASE_WORKFLOW_STEPS.find((s) => s.id === "procedure-progress")!
              .href,
          );
      } else if (fileSession.dsRecommendation === "recommend") {
        message =
          "DS recommendation is set. Continue to track procedure progress on the file.";
        primaryLabel = "Continue to procedure progress";
        primaryDisabled = false;
        onPrimary = () => {
          if (completeClearanceAndContinue() && next) {
            router.push(next.href);
          }
        };
      } else if (fileSession.dsRecommendation === "not") {
        message =
          "File marked as not recommended. You can still review procedure progress or return to documents.";
        primaryLabel = "View procedure progress";
        primaryDisabled = false;
        onPrimary = () => router.push(next?.href ?? "");
      } else {
        message =
          "Record the DS recommendation below, then continue to procedure progress.";
        primaryLabel = "Continue to procedure progress";
        primaryDisabled = true;
      }
      break;
    case "procedure-progress":
      message = isStepComplete("procedure-progress")
        ? "Workflow complete for this file in this session. Select another file or review an earlier step."
        : "Complete required documents and agency clearance to finish the guided path.";
      primaryLabel = "Back to file search";
      primaryDisabled = false;
      onPrimary = () => router.push(LEASE_WORKFLOW_STEPS[0].href);
      break;
    default:
      break;
  }

  return (
    <div className={styles.bar}>
      <p className={styles.message}>{message}</p>
      <div className={styles.actions}>
        {prev ? (
          <Button href={prev.href} variant="secondary">
            ← {prev.shortLabel}
          </Button>
        ) : null}
        {onPrimary ? (
          <Button
            type="button"
            variant="primary"
            disabled={primaryDisabled}
            onClick={onPrimary}
          >
            {primaryLabel}
          </Button>
        ) : (
          <Button
            href={next?.href ?? LEASE_WORKFLOW_STEPS[0].href}
            variant="primary"
          >
            {primaryLabel}
          </Button>
        )}
      </div>
    </div>
  );
}