"use client";

import { ProjectFulfillmentWorkspace } from "@/modules/workflow-governance/components/ProjectFulfillmentWorkspace";
import { ApplicantWorkflowProgress } from "@/modules/workflow-governance/components/ApplicantWorkflowProgress";
import React, { useCallback, useEffect, useState } from "react";
import { useParams } from "next/navigation";
import Link from "next/link";
import { PageLayout, PageHeading } from "@/shared/components/PageLayout";
import { StatusBadge } from "@/shared/components/StatusBadge";
import { Button } from "@/shared/components/Button";
import { LoadingState } from "@/shared/components/LoadingState";
import { ErrorMessage } from "@/shared/components/ErrorMessage";
import {
  applicantWorkflowNavItems,
  WORKFLOW_GOVERNANCE_BASE,
} from "@/shared/constants/navigation";
import {
  getApplicantTracking,
  respondToCorrection,
} from "@/modules/workflow-governance/services/workflowGovernanceApi";
import type {
  ApplicantCaseTrackingDto,
  ApplicantCorrectionNoticeDto,
} from "@/modules/workflow-governance/types/caseManagement";
import styles from "./ApplicantTrackingPage.module.css";
import { applicantCorrectionStatus, applicantFacingInstruction } from "@/modules/workflow-governance/services/correctionUx";
import { ApplicantStatusLine } from "@/modules/workflow-governance/components/ApplicantStatusLine";

export default function ApplicantTrackingPage() {
  const params = useParams();
  const rawRef = params.reference as string;
  const applicationReference = decodeURIComponent(rawRef || "");

  const [tracking, setTracking] = useState<ApplicantCaseTrackingDto | null>(null);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);

  // Correction fulfillment state
  const [responseFiles, setResponseFiles] = useState<Record<string, File | null>>({});
  const [responseNotes, setResponseNotes] = useState<Record<string, string>>({});
  const [submittingResponseId, setSubmittingResponseId] = useState<string | null>(null);
  const [itemErrors, setItemErrors] = useState<Record<string, string>>({});
  const [submissionSuccessMessage, setSubmissionSuccessMessage] = useState<string | null>(null);
  const [submissionErrorMessage, setSubmissionErrorMessage] = useState<string | null>(null);

  const fetchTrackingData = useCallback(async () => {
    setIsLoading(true);
    setError(null);
    try {
      const data = await getApplicantTracking(applicationReference, "applicant");
      setTracking(data);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Unable to load application tracking.";
      setError(msg);
    } finally {
      setIsLoading(false);
    }
  }, [applicationReference]);

  const handleRespondToNotice = async (notice: ApplicantCorrectionNoticeDto, e: React.FormEvent) => {
    e.preventDefault();
    const responseFile = responseFiles[notice.requestId];
    const responseText = responseNotes[notice.requestId] || "";
    if (!tracking || (!responseFile && !responseText.trim())) {
      setItemErrors((current) => ({ ...current, [notice.requestId]: "Please enter a response, attach a file, or both." }));
      return;
    }

    setSubmittingResponseId(notice.requestId);
    setItemErrors((current) => ({ ...current, [notice.requestId]: "" }));
    setSubmissionSuccessMessage(null);
    setSubmissionErrorMessage(null);

    try {
      const formData = new FormData();
      if (responseFile) formData.append("file", responseFile);
      formData.append("expectedRevision", String(notice.revision));
      if (responseText) {
        formData.append("applicantResponseNotes", responseText);
      }

      await respondToCorrection(
        tracking.leaseCaseId,
        notice.requestId,
        formData,
        "applicant"
      );

      setSubmissionSuccessMessage(
        `Your response for "${notice.friendlyItemName || notice.requiredSectionId || notice.requiredClassificationCode || "correction"}" was submitted for officer review.`
      );
      setResponseFiles((current) => ({ ...current, [notice.requestId]: null }));
      setResponseNotes((current) => ({ ...current, [notice.requestId]: "" }));
      await fetchTrackingData();
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Failed to submit document response.";
      setSubmissionErrorMessage(msg);
    } finally {
      setSubmittingResponseId(null);
    }
  };

  useEffect(() => {
    if (applicationReference) {
      const timer = window.setTimeout(() => { void fetchTrackingData(); }, 0);
      return () => window.clearTimeout(timer);
    }
  }, [applicationReference, fetchTrackingData]);

  return (
    <PageLayout
      navigationItems={applicantWorkflowNavItems}
      navigationBasePath={WORKFLOW_GOVERNANCE_BASE}
    >
      <div className={styles.backLink}>
        <Link href="/workflow-governance/applicant/tracking">← Lookup Another Application</Link>
      </div>

      <PageHeading
        title={`Application Tracking: ${applicationReference}`}
        subtitle="Current administrative status and milestone progression for your state land lease proposal."
        action={
          <Button variant="secondary" onClick={fetchTrackingData} disabled={isLoading}>
            Refresh Status
          </Button>
        }
      />

      {tracking && tracking.correctionNotices.some((notice) => notice.status === "Pending" || notice.status === "ChangesRequested") && (
        <a className={styles.actionBanner} href="#applicant-corrections">
          <strong>Action required</strong>
          <span>{tracking.correctionNotices.filter((notice) => notice.status === "Pending" || notice.status === "ChangesRequested").length} correction request(s) need your response.</span>
          <span aria-hidden="true">Review now →</span>
        </a>
      )}

      {isLoading ? (
        <LoadingState message="Verifying application access and loading status..." />
      ) : error || !tracking ? (
        <ErrorMessage
          title="Tracking Information Unavailable"
          message={
            error ||
            "Could not locate an active application matching this reference number under your authenticated account."
          }
        />
      ) : (
        <div className={styles.trackingContainer}>
          {/* Top Status Overview */}
          <div className={styles.overviewCard}>
            <div className={styles.overviewRow}>
              <div>
                <span className={styles.metaLabel}>Current Stage</span>
                <h2 className={styles.stageTitle}>{tracking.currentMilestone}</h2>
                <ApplicantStatusLine statusLine={tracking.statusLine} />
                <span className={styles.submittedOn}>
                  Submitted on {new Date(tracking.createdAt).toLocaleDateString(undefined, {
                    year: "numeric",
                    month: "long",
                    day: "numeric",
                  })}
                </span>
              </div>
              <div className={styles.statusBox}>
                <span className={styles.metaLabel}>Overall Case Status</span>
                <div style={{ marginTop: "0.35rem" }}>
                  <StatusBadge
                    tone={
                      tracking.status === "ApprovedWithConditions" || tracking.status === "HandedOff"
                        ? "success"
                        : tracking.status === "InWorkflow"
                        ? "primary"
                        : "neutral"
                    }
                  >
                    {tracking.status}
                  </StatusBadge>
                </div>
              </div>
            </div>

            {/* Progress Bar */}
            <div className={styles.progressSection}>
              <div className={styles.progressBar}>
                <div
                  className={styles.progressFill}
                  style={{
                    width: `${Math.round(
                      (tracking.completedMilestonesCount / tracking.totalMilestonesCount) * 100
                    )}%`,
                  }}
                />
              </div>
              <div className={styles.progressMeta}>
                <span>
                  {tracking.completedMilestonesCount} of {tracking.totalMilestonesCount} Stages Completed
                </span>
                <span>
                  {Math.round(
                    (tracking.completedMilestonesCount / tracking.totalMilestonesCount) * 100
                  )}
                  % Complete
                </span>
              </div>
            </div>
          </div>

          {/* Action Required: Correction Notices */}
          {tracking.correctionNotices && tracking.correctionNotices.length > 0 && (
            <div className={styles.correctionSection} id="applicant-corrections">
              <div className={styles.correctionHeader}>
                <div>
                  <h3>Action required</h3>
                  <p>The reviewing officer needs some additional information before your application can continue.</p>
                  {tracking.correctionNotices.length > 1 && <p>Please respond to each request below.</p>}
                </div>
                <StatusBadge tone="warning">
                  {tracking.correctionNotices.filter((n) => n.status === "Pending").length} Pending Notice(s)
                </StatusBadge>
              </div>

              {submissionSuccessMessage && (
                <div style={{ background: "#ecfdf5", border: "1px solid #a7f3d0", color: "#065f46", padding: "0.85rem 1rem", borderRadius: "8px", fontSize: "0.875rem" }}>
                  {submissionSuccessMessage}
                </div>
              )}

              {submissionErrorMessage && (
                <div style={{ background: "#fef2f2", border: "1px solid #fecaca", color: "#991b1b", padding: "0.85rem 1rem", borderRadius: "8px", fontSize: "0.875rem" }}>
                  {submissionErrorMessage}
                </div>
              )}

              <div className={styles.noticesList}>
                {tracking.correctionNotices.map((notice) => {
                  const isPending = (notice.status === "Pending" || notice.status === "ChangesRequested");
                  const isSubmitting = submittingResponseId === notice.requestId;

                  return (
                    <div key={notice.requestId} className={styles.noticeCard}>
                      <div className={styles.noticeTop}>
                        <span className={styles.noticeActionTag}>
                          {notice.friendlyItemName || notice.requiredSectionId || notice.requiredClassificationCode || "Correction required"}
                        </span>
                        <StatusBadge tone={notice.status === "AcceptedAwaitingReassessment" ? "neutral" : "warning"}>
                          {applicantCorrectionStatus(notice.status)}
                        </StatusBadge>
                      </div>

                      <div className={styles.noticeInstructions}>
                        <span>What we need</span>
                        <p>{applicantFacingInstruction(notice.friendlyItemName || "proposal information", notice.instructions)}</p>
                      </div>

                      <div className={styles.noticeMeta}>
                        Requested on {new Date(notice.requestedAt).toLocaleDateString()}
                        {notice.dueDate && ` | Due Date: ${new Date(notice.dueDate).toLocaleDateString()}`}
                      </div>

                      {isPending && (
                        <form onSubmit={(e) => handleRespondToNotice(notice, e)} className={styles.respondForm}>
                          {notice.status === "ChangesRequested" && notice.reviewReason && <div className={styles.rejectionReason}><strong>More information required</strong><p>{notice.reviewReason}</p></div>}
                          {notice.status === "ChangesRequested" && (notice.applicantResponse || notice.attachmentFileName) && <div className={styles.previousResponse}><strong>Previous response</strong>{notice.applicantResponse && <p>{notice.applicantResponse}</p>}{notice.attachmentFileName && <p>Attachment: {notice.attachmentFileName}</p>}</div>}
                          <label>Your response<textarea value={responseNotes[notice.requestId] || ""} onChange={(e) => setResponseNotes((current) => ({ ...current, [notice.requestId]: e.target.value }))} placeholder="Enter your response" className={styles.notesInput}/></label>
                          <label>Supporting file (optional)<input type="file" accept=".pdf,.png,.jpg,.jpeg" onChange={(e) => setResponseFiles((current) => ({ ...current, [notice.requestId]: e.target.files?.[0] || null }))} className={styles.fileInput}/></label>
                          <p className={styles.responseHint}>You can provide a written response, a supporting file, or both.</p>
                          {itemErrors[notice.requestId] && <p className={styles.itemError} role="alert">{itemErrors[notice.requestId]}</p>}
                          <div className={styles.submitRow}><Button variant="primary" type="submit" disabled={isSubmitting}>{isSubmitting ? "Submitting..." : "Submit this response"}</Button></div>
                        </form>
                      )}

                      {!isPending && (
                        <div style={{ fontSize: "0.85rem", color: "#059669", fontWeight: 600 }}>
                          {notice.applicantResponse && <p><strong>Your submitted response:</strong> {notice.applicantResponse}</p>}
                          {notice.attachmentFileName && <p><strong>Attachment:</strong> {notice.attachmentFileName}</p>}
                          {notice.submittedAt && <p>Submitted {new Date(notice.submittedAt).toLocaleString()}</p>}
                          {notice.status === "ChangesRequested" && notice.reviewReason && <p><strong>Officer note:</strong> {notice.reviewReason}</p>}
                          <p>{applicantCorrectionStatus(notice.status)}</p>
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
          )}

          <ApplicantWorkflowProgress caseId={tracking.leaseCaseId} />
          <ProjectFulfillmentWorkspace caseId={tracking.leaseCaseId} assignedOnly />

          {/* Milestone Stepper */}
          <div className={styles.timelineSection}>
            <h3 className={styles.sectionHeading}>Governance Milestones</h3>
            <div className={styles.stepper}>
              {tracking.milestones.map((m, idx) => {
                const isCompleted = m.state === "Completed";
                const isInProgress = m.state === "InProgress";

                return (
                  <div
                    key={m.milestoneKey}
                    className={`${styles.stepItem} ${
                      isCompleted
                        ? styles.stepCompleted
                        : isInProgress
                        ? styles.stepInProgress
                        : styles.stepPending
                    }`}
                  >
                    <div className={styles.stepIndicator}>
                      {isCompleted ? "✓" : idx + 1}
                    </div>
                    <div className={styles.stepContent}>
                      <div className={styles.stepHeader}>
                        <h4 className={styles.stepTitle}>{m.title}</h4>
                        <StatusBadge
                          tone={
                            isCompleted ? "success" : isInProgress ? "primary" : "neutral"
                          }
                        >
                          {m.state}
                        </StatusBadge>
                      </div>
                      <p className={styles.stepDescription}>{m.description}</p>
                      {m.updatedAt && (
                        <span className={styles.stepTimestamp}>
                          Updated: {new Date(m.updatedAt).toLocaleString()}
                        </span>
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          </div>

          {/* Submitted Documents Status */}
          <div className={styles.documentsSection}>
            <h3 className={styles.sectionHeading}>Submitted Application Documents</h3>
            <div className={styles.docTableCard}>
              <table className={styles.docTable}>
                <thead>
                  <tr>
                    <th>Category</th>
                    <th>Filename</th>
                    <th>Status</th>
                    <th>Uploaded At</th>
                  </tr>
                </thead>
                <tbody>
                  {tracking.documents.map((doc) => (
                    <tr key={doc.documentId}>
                      <td>
                        <strong>{doc.logicalCategory}</strong>
                      </td>
                      <td>{doc.originalFileName}</td>
                      <td>
                        <StatusBadge
                          tone={
                            doc.processingStatus === "Verified" || doc.processingStatus === "DataExtracted"
                              ? "success"
                              : doc.processingStatus === "Processing" || doc.processingStatus === "QueuedForExtraction"
                              ? "primary"
                              : "neutral"
                          }
                        >
                          {doc.processingStatus}
                        </StatusBadge>
                      </td>
                      <td>{new Date(doc.uploadedAt).toLocaleString()}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}
    </PageLayout>
  );
}
