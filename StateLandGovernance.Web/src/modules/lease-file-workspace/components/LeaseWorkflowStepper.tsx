"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import {
  LEASE_WORKFLOW_STEPS,
  type LeaseWorkflowStepId,
} from "../data/leaseWorkflow";
import { useLeaseFileWorkspace } from "../context/LeaseFileWorkspaceContext";
import styles from "./LeaseWorkflowStepper.module.css";

function stepIdFromPath(pathname: string): LeaseWorkflowStepId | null {
  const match = LEASE_WORKFLOW_STEPS.find((step) =>
    pathname.includes(step.href),
  );
  return match?.id ?? null;
}

export function LeaseWorkflowStepper() {
  const pathname = usePathname() ?? "";
  const currentId = stepIdFromPath(pathname);
  const { isStepComplete, selectedRecord } = useLeaseFileWorkspace();

  return (
    <nav className={styles.nav} aria-label="Lease file workflow">
      <ol className={styles.list}>
        {LEASE_WORKFLOW_STEPS.map((step, index) => {
          const done = isStepComplete(step.id);
          const current = step.id === currentId;
          const blocked = !selectedRecord && step.id !== "file-search";

          return (
            <li
              key={step.id}
              className={[
                styles.item,
                current ? styles.itemCurrent : "",
                done ? styles.itemDone : "",
                blocked ? styles.itemBlocked : "",
              ]
                .filter(Boolean)
                .join(" ")}
            >
              <Link
                href={
                  selectedRecord || step.id === "file-search"
                    ? step.href
                    : LEASE_WORKFLOW_STEPS[0].href
                }
                className={styles.link}
                aria-current={current ? "step" : undefined}
                onClick={(e) => {
                  if (blocked) {
                    e.preventDefault();
                  }
                }}
                title={
                  blocked ? "Select a file on File search first" : undefined
                }
              >
                <span className={styles.marker} aria-hidden>
                  {done ? "✓" : index + 1}
                </span>
                <span className={styles.label}>{step.label}</span>
              </Link>
            </li>
          );
        })}
      </ol>
    </nav>
  );
}