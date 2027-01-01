"use client";

import React, { useEffect, useState } from "react";
import Link from "next/link";
import { PageLayout, PageHeading } from "@/shared/components/PageLayout";
import { StatusBadge } from "@/shared/components/StatusBadge";
import { Button } from "@/shared/components/Button";
import { LoadingState } from "@/shared/components/LoadingState";
import { ErrorMessage } from "@/shared/components/ErrorMessage";
import { EmptyState } from "@/shared/components/EmptyState";
import {
  workflowGovernanceNavItems,
  WORKFLOW_GOVERNANCE_BASE,
} from "@/shared/constants/navigation";
import { listCases } from "@/modules/workflow-governance/services/workflowGovernanceApi";
import type { LeaseCaseSummary } from "@/modules/workflow-governance/types/caseManagement";
import styles from "./CasesPage.module.css";

const PAGE_SIZE = 15;

export default function CasesQueuePage() {
  const [cases, setCases] = useState<LeaseCaseSummary[]>([]);
  const [totalCount, setTotalCount] = useState<number>(0);
  const [page, setPage] = useState<number>(0);
  // A DS officer should never start from a cross-office queue.  The server still
  // enforces the assignment scope; this keeps the normal PP1 screen clear too.
  const [myCasesOnly, setMyCasesOnly] = useState<boolean>(true);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);

  const fetchCases = async (targetPage: number, mineOnly: boolean) => {
    setIsLoading(true);
    setError(null);
    try {
      const response = await listCases(targetPage * PAGE_SIZE, PAGE_SIZE, mineOnly, "officer");
      setCases(response.items || []);
      setTotalCount(response.totalCount || 0);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Failed to load lease cases.";
      setError(msg);
    } finally {
      setIsLoading(false);
    }
  };

  useEffect(() => {
    fetchCases(page, myCasesOnly);
  }, [page, myCasesOnly]);

  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));

  return (
    <PageLayout
      navigationItems={workflowGovernanceNavItems}
      navigationBasePath={WORKFLOW_GOVERNANCE_BASE}
      navigationLabel="Workflow Governance navigation"
    >
      <PageHeading
        title="My case queue"
        subtitle="Open an assigned application to verify the proposal and prepare its review workflow."
      />

      {/* KPI Cards */}
      <div className="cardGrid" style={{ marginBottom: "1.5rem" }}>
        <div className="statCard">
          <p className="statLabel">Assigned to me</p>
          <p className="statValue">{totalCount}</p>
          <p className="statHint">Applications waiting for your review</p>
        </div>
        <div className="statCard">
          <p className="statLabel">Facts verified</p>
          <p className="statValue">
            {cases.filter((c) => c.currentVerifiedFactSnapshotId).length}
          </p>
          <p className="statHint">Applications with a saved fact assessment</p>
        </div>
      </div>

      {/* Filter and Control Bar */}
      <div className={styles.filterBar}>
        <div className={styles.filterOptions}>
          <label className={styles.checkboxLabel}>
            <input
              type="checkbox"
              checked={myCasesOnly}
              onChange={(e) => {
                setMyCasesOnly(e.target.checked);
                setPage(0);
              }}
            />
            <span>Show only my assigned applications</span>
          </label>
        </div>
        <div className={styles.paginationControls}>
          <span className={styles.pageIndicator}>
            Page {page + 1} of {totalPages} ({totalCount} cases)
          </span>
          <Button
            variant="secondary"
            disabled={page === 0 || isLoading}
            onClick={() => setPage((p) => Math.max(0, p - 1))}
          >
            Previous
          </Button>
          <Button
            variant="secondary"
            disabled={page >= totalPages - 1 || isLoading}
            onClick={() => setPage((p) => p + 1)}
          >
            Next
          </Button>
        </div>
      </div>

      {/* Main Content Area */}
      {isLoading ? (
        <LoadingState message="Loading lease cases from governance repository..." />
      ) : error ? (
        <ErrorMessage
          title="Unable to Retrieve Case Queue"
          message={error}
        />
      ) : cases.length === 0 ? (
        <EmptyState
          title="No Lease Cases Found"
          description={
            myCasesOnly
              ? "You have not registered any lease cases under your officer account yet."
              : "No lease cases have been registered in the governance system."
          }
          action={undefined}
        />
      ) : (
        <div className={styles.tableContainer}>
          <table className={styles.caseTable}>
            <thead>
              <tr>
                <th>Reference</th>
                <th>Project</th>
                <th>Location</th>
                <th>Current stage</th>
                <th>Submitted</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              {cases.map((item) => {
                const extentDisplay = item.proposalIntake?.requestedExtentValue
                  ? `${item.proposalIntake.requestedExtentValue} ${item.proposalIntake.requestedExtentUnit || "Acres"}`
                  : "Not specified";

                const hasSnapshot = Boolean(item.currentVerifiedFactSnapshotId);

                return (
                  <tr key={item.id} className={styles.tableRow}>
                    <td className={styles.referenceCell}>
                      <span className={styles.refCode}>{item.applicationReference}</span>
                      <span className={styles.caseIdSub}>{item.id.slice(0, 8)}…</span>
                    </td>
                    <td>
                      <div className={styles.purposeText}>
                        {item.proposalIntake?.purpose || "Lease Proposal"}
                      </div>
                      <div className={styles.extentText}>{extentDisplay}</div>
                    </td>
                    <td>
                      {hasSnapshot ? (
                        <StatusBadge tone="success">Snapshot Linked</StatusBadge>
                      ) : (
                        <StatusBadge tone="warning">Verify extracted facts</StatusBadge>
                      )}
                    </td>
                    <td className={styles.dateCell}>
                      {new Date(item.createdAt).toLocaleDateString(undefined, {
                        year: "numeric",
                        month: "short",
                        day: "numeric",
                      })}
                    </td>
                    <td>
                      <Link href={`/workflow-governance/cases/${item.id}`}>
                        <Button variant="secondary">Open case</Button>
                      </Link>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </PageLayout>
  );
}
