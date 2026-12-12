"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { apiGet } from "@/lib/apiClient";
import { PageHeading, PageLayout } from "@/shared/components/PageLayout";
import {
  applicantWorkflowNavItems,
  WORKFLOW_GOVERNANCE_BASE,
} from "@/shared/constants/navigation";
import {
  workflowAuthRole,
  workflowDevelopmentHeaders,
} from "@/modules/workflow-governance/services/workflowDevelopmentHeaders";
import styles from "../WorkflowTasks.module.css";

type Item = {
  caseId: string;
  applicationReference: string;
  status: string;
  createdAt: string;
  responsibleOffice?: string;
  assignmentStatus: string;
  pendingCorrectionCount: number;
  submittedCorrectionCount: number;
};

function applicationStatus(item: Item) {
  if (item.pendingCorrectionCount > 0) return "Correction required";
  if (item.submittedCorrectionCount > 0) return "Under correction review";
  if (item.assignmentStatus === "Awaiting intake assignment") {
    return "Awaiting assignment";
  }
  if (item.status === "Draft") return "Under initial review";
  if (item.status === "InWorkflow") return "Workflow generated";
  return item.status.replace(/([a-z])([A-Z])/g, "$1 $2");
}

export default function MyApplications() {
  const [items, setItems] = useState<Item[]>([]);
  const [error, setError] = useState("");
  const [loaded, setLoaded] = useState(false);

  useEffect(() => {
    void apiGet<Item[]>(
      "/api/workflow-governance/intake-assignments/applicant",
      workflowDevelopmentHeaders("applicant"),
      workflowAuthRole("applicant"),
    )
      .then(setItems)
      .catch((e: Error) => setError(e.message))
      .finally(() => setLoaded(true));
  }, []);

  const actionCount = useMemo(
    () => items.reduce((count, item) => count + item.pendingCorrectionCount, 0),
    [items],
  );

  return (
    <PageLayout
      navigationItems={applicantWorkflowNavItems}
      navigationBasePath={WORKFLOW_GOVERNANCE_BASE}
    >
      <PageHeading
        title="My applications"
        subtitle="See each proposal, its current status, and anything you need to fix."
        action={
          <div
            style={{
              display: "flex",
              gap: "0.75rem",
              flexWrap: "wrap",
              alignItems: "center",
            }}
          >
            <Link href="/workflow-governance/applicant/complaints">
              Submit or track a complaint
            </Link>
            <Link
              className={styles.primaryAction}
              href="/workflow-governance/applicant/intake"
            >
              Submit new proposal
            </Link>
          </div>
        }
      />

      <section className={styles.summary} aria-label="Application summary">
        <div>
          <span>Applications</span>
          <strong>{items.length}</strong>
        </div>
        <div>
          <span>Need your action</span>
          <strong>{actionCount}</strong>
        </div>
      </section>

      {error && (
        <p className={styles.error} role="alert">
          {error}
        </p>
      )}
      {!loaded && (
        <p className={styles.message}>Loading your applications…</p>
      )}
      {loaded && !error && items.length === 0 && (
        <div className={styles.empty}>
          <h2>No applications yet</h2>
          <p>Submit a proposal to begin the lease review process.</p>
        </div>
      )}

      <div className={styles.list}>
        {items.map((item) => (
          <article
            className={`${styles.card} ${
              item.pendingCorrectionCount > 0 ? styles.actionCard : ""
            }`}
            key={item.caseId}
          >
            <div className={styles.cardBody}>
              <p className={styles.kicker}>Application reference</p>
              <h2>{item.applicationReference}</h2>
              {item.pendingCorrectionCount > 0 && (
                <p className={styles.actionNotice}>
                  <strong>Action required:</strong> Please respond to{" "}
                  {item.pendingCorrectionCount} correction request
                  {item.pendingCorrectionCount === 1 ? "" : "s"}.
                </p>
              )}
              {item.submittedCorrectionCount > 0 && (
                <p className={styles.reviewNotice}>
                  Your correction response is being reviewed.
                </p>
              )}
              <dl className={styles.details}>
                <div>
                  <dt>Current status</dt>
                  <dd>{applicationStatus(item)}</dd>
                </div>
                <div>
                  <dt>Submitted</dt>
                  <dd>{new Date(item.createdAt).toLocaleDateString()}</dd>
                </div>
                <div>
                  <dt>Responsible office</dt>
                  <dd>{item.responsibleOffice || "Not assigned yet"}</dd>
                </div>
              </dl>
            </div>
            <Link
              className={styles.taskLink}
              href={`/workflow-governance/applicant/tracking/${encodeURIComponent(
                item.applicationReference,
              )}`}
            >
              {item.pendingCorrectionCount > 0
                ? "Respond to correction"
                : "View application"}{" "}
              <span aria-hidden="true">→</span>
            </Link>
          </article>
        ))}
      </div>
    </PageLayout>
  );
}