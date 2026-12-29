"use client";
import { ProposalEvidenceViewer } from "@/modules/workflow-governance/components/ProposalEvidenceViewer";
import { reviewFilters, matchesFactFilter, type ReviewFilter } from "@/modules/workflow-governance/services/reviewFilters";
import { PostWorkflowGovernanceWorkspace } from "@/modules/workflow-governance/components/PostWorkflowGovernanceWorkspace";
import { HumanEvidenceWorkspace } from "@/modules/workflow-governance/components/HumanEvidenceWorkspace";
import { factRowGuidance } from "@/modules/workflow-governance/services/factRowGuidance";
import { humanEvidenceFields } from "@/modules/workflow-governance/services/humanEvidenceFacts";

import { assessmentState } from "@/modules/workflow-governance/services/assessmentState";
import React, { useEffect, useState, useId, useTransition } from "react";
import { useParams, useRouter } from "next/navigation";
import Link from "next/link";
import { PageLayout, PageHeading } from "@/shared/components/PageLayout";
import { StatusBadge } from "@/shared/components/StatusBadge";
import { Button } from "@/shared/components/Button";
import { LoadingState } from "@/shared/components/LoadingState";
import { ErrorMessage } from "@/shared/components/ErrorMessage";
import {
  workflowGovernanceNavItems,
  WORKFLOW_GOVERNANCE_BASE,
} from "@/shared/constants/navigation";
import {
  getCaseDetail,
  reanalyzeDocument,
  verifyFact,
  publishSnapshot,
  addSupportingDocument,
  downloadCaseDocument,
  getCaseCompletenessSummary,
  assessProposalContent,
  reviewCorrection,
} from "@/modules/workflow-governance/services/workflowGovernanceApi";
import type {
  CaseDetailResponse,
  CaseGovernedFieldRowDto,
  CaseDocumentSummaryDto,
  VerifyFactApiRequest,
  CaseCompletenessSummaryResponse,
  CaseCorrectionRequestDto,
} from "@/modules/workflow-governance/types/caseManagement";
import styles from "./CaseDetailPage.module.css";
import { ProjectFulfillmentWorkspace } from "@/modules/workflow-governance/components/ProjectFulfillmentWorkspace";
import { WorkflowExecutionWorkspace } from "@/modules/workflow-governance/components/WorkflowExecutionWorkspace";
import { TemplateCompletenessReview } from "@/modules/workflow-governance/components/TemplateCompletenessReview";
import { WorkflowPlanWorkspace } from "@/modules/workflow-governance/components/WorkflowPlanWorkspace";
import { selectedProposalDocument } from "@/modules/workflow-governance/services/proposalWorkspaceSelection";
import { EvaluationWorkspace } from "@/modules/workflow-governance/components/EvaluationWorkspace";
import { canOpenCaseReviewStep, caseReviewSteps, caseReviewStepState, caseReviewStepSummary, isActiveCaseReviewStep, isCaseReviewStep, type CaseReviewProgress, type CaseReviewStep } from "@/modules/workflow-governance/services/caseReviewFlow";
import { applicantCorrectionStatus, correctionPackageStatus } from "@/modules/workflow-governance/services/correctionUx";
import { ScreeningResultPanel } from "@/modules/workflow-governance/components/ScreeningResultPanel";
import { getCaseScreening, runCaseScreening } from "@/modules/workflow-governance/services/caseScreeningApi";
import { parseParcelId } from "@/modules/workflow-governance/services/screeningParcel";
import { acknowledgeExtentDifference } from "@/modules/workflow-governance/services/extentAcknowledgementApi";
import { confirmParcelLink, confirmParcelLinkBody, declareNotCovered, declareNotCoveredBody, getParcelLink, NO_C1_SPATIAL_EVIDENCE_LABEL, parcelLinkState, type ParcelLinkState } from "@/modules/workflow-governance/services/parcelLinkApi";
import { isDemoScreeningBypassEnabled, runScreeningWithBlockFallback, screeningCanContinue, screeningStepSummary } from "@/modules/workflow-governance/services/screeningView";
import type { CaseScreeningState } from "@/modules/workflow-governance/types/caseScreening";

export default function CaseDetailPage() {
  const params = useParams();
  const caseId = params.caseId as string;
  const router = useRouter();

  const [detail, setDetail] = useState<CaseDetailResponse | null>(null);
  const [completenessSummary, setCompletenessSummary] = useState<CaseCompletenessSummaryResponse | null>(null);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [activeTab, setActiveTab] = useState<CaseReviewStep | "documents" | "execution" | "fulfillment" | "governance" | "evaluation">("facts");
  // Screening state comes from C3 (GET /screening). Nothing is stored in the browser.
  const [screeningState, setScreeningState] = useState<CaseScreeningState | null>(null);
  const [screeningLoading, setScreeningLoading] = useState(false);
  const [screeningRunning, setScreeningRunning] = useState(false);
  const [screeningError, setScreeningError] = useState<string | null>(null);
  const [screeningNotice, setScreeningNotice] = useState<string | null>(null);
  // Optional C1 parcel for screening: from ?parcelId= in the URL (valid GUIDs only) or entered in the screening panel.
  const [screeningParcelId, setScreeningParcelId] = useState<string | undefined>(undefined);
  // The officer-confirmed parcel link is read from C3. A parcel from the URL is only a proposal until it is confirmed.
  const [parcelLink, setParcelLink] = useState<ParcelLinkState | null>(null);
  const [parcelConfirming, setParcelConfirming] = useState(false);
  const [acknowledging, setAcknowledging] = useState(false);
  const [acknowledgeError, setAcknowledgeError] = useState<string | null>(null);
  const [parcelConfirmError, setParcelConfirmError] = useState<string | null>(null);
  const [declaringNotCovered, setDeclaringNotCovered] = useState(false);
  const [declareNotCoveredError, setDeclareNotCoveredError] = useState<string | null>(null);
  // Local demonstration only: held in memory, lost on reload, never sent to the server.
  const [demoContinue, setDemoContinue] = useState(false);
  useEffect(()=>{const open=(event:Event)=>{const eventDetail=(event as CustomEvent<string | { view: string; factCode?: string }>).detail;const view=typeof eventDetail === "string" ? eventDetail : eventDetail.view;if(isCaseReviewStep(view))setActiveTab(view);if(typeof eventDetail !== "string" && eventDetail.factCode){const field=detail?.fieldInventory.find(item=>item.factCode===eventDetail.factCode);if(field)setSelectedField(field);}};window.addEventListener("open-case-view",open);return()=>window.removeEventListener("open-case-view",open);},[detail]);
  useEffect(()=>{const view=new URLSearchParams(window.location.search).get("view");if(isCaseReviewStep(view))setActiveTab(view);},[caseId]);
  useEffect(()=>{setScreeningParcelId(parseParcelId(new URLSearchParams(window.location.search).get("parcelId")));},[caseId]);
  useEffect(() => {
    setScreeningState(null); setScreeningError(null); setScreeningNotice(null); setDemoContinue(false);
  }, [caseId]);
  useEffect(() => {
    if (activeTab !== "screening") return;
    let cancelled = false;
    // A 403 here means the caller is not the assigned officer; the panel then shows no link instead of failing.
    getParcelLink(caseId).then(link => { if (!cancelled) setParcelLink(link); }).catch(() => { if (!cancelled) setParcelLink(null); });
    return () => { cancelled = true; };
  }, [caseId, activeTab]);
  useEffect(() => {
    if (activeTab !== "screening" && activeTab !== "planning") return;
    let cancelled = false;
    setScreeningLoading(true);
    getCaseScreening(caseId, undefined, screeningParcelId)
      .then(state => { if (!cancelled) { setScreeningState(state); setScreeningError(null); } })
      .catch(loadError => { if (!cancelled) setScreeningError(loadError instanceof Error ? loadError.message : "The screening state could not be loaded."); })
      .finally(() => { if (!cancelled) setScreeningLoading(false); });
    return () => { cancelled = true; };
  }, [caseId, activeTab, screeningParcelId]);
  const [selectedAnalysisRunId, setSelectedAnalysisRunId] = useState<string | undefined>();

  // Reanalysis and action states
  const [isActionInProgress, setIsActionInProgress] = useState<boolean>(false);
  const [downloadingDocId, setDownloadingDocId] = useState<string | null>(null);
  const [actionSuccessMessage, setActionSuccessMessage] = useState<string | null>(null);
  const [actionErrorMessage, setActionErrorMessage] = useState<string | null>(null);

  const [reviewReasons, setReviewReasons] = useState<Record<string, string>>({});

  const handleReviewCorrection = async (request: CaseCorrectionRequestDto, accept: boolean) => {
    setIsActionInProgress(true);
    setActionErrorMessage(null);
    try {
      await reviewCorrection(caseId, request.id, accept, reviewReasons[request.id] || "", request.revision);
      await loadCaseData(true);
      setActionSuccessMessage(accept ? "Submission accepted. Reassess the proposal to confirm the updated content." : "Further changes requested.");
    } catch (err: unknown) {
      setActionErrorMessage(err instanceof Error ? err.message : "Review failed.");
    } finally {
      setIsActionInProgress(false);
    }
  };

  // Verification modal / inline state
  const [factFilter,setFactFilter]=useState<ReviewFilter>("All");
  const [saveAndNext,setSaveAndNext]=useState(false);
  const [selectedField, setSelectedField] = useState<CaseGovernedFieldRowDto | null>(null);
  const [decisionType, setDecisionType] = useState<"Confirm" | "Correct" | "MarkUnsupported">("Confirm");
  const [correctedValue, setCorrectedValue] = useState<string>("");
  const [officerReason, setOfficerReason] = useState<string>("");

  // Document upload state
  const [uploadCategory, setUploadCategory] = useState<string>("SupportingDocument");
  const [uploadFile, setUploadFile] = useState<File | null>(null);
  const [isUploadingDoc, setIsUploadingDoc] = useState<boolean>(false);

  const fileInputId = useId();

  const handleDownload = async (doc: CaseDocumentSummaryDto) => {
    if (!detail) return;
    setDownloadingDocId(doc.documentId);
    setActionErrorMessage(null);
    try {
      await downloadCaseDocument(
        detail.leaseCaseId,
        doc.documentId,
        doc.activeVersionId,
        doc.originalFileName,
        "officer"
      );
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Failed to download document.";
      setActionErrorMessage(msg);
    } finally {
      setDownloadingDocId(null);
    }
  };

  const loadCaseData = async (retainEditor = false, analysisRunId = selectedAnalysisRunId) => {
    if (!retainEditor) { setIsLoading(true); setDetail(null); setCompletenessSummary(null); }
    setError(null);
    try {
      const [data, comp] = await Promise.all([
        getCaseDetail(caseId, "officer", undefined, analysisRunId),
        getCaseCompletenessSummary(caseId, "officer"),
      ]);
      if (data.fieldInventory.length === 0) throw new Error("Officer access is required to load the Proposal fact inventory. Sign in with your assigned officer identity.");
      setDetail(data);
      setCompletenessSummary(comp);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Failed to load case workspace.";
      setError(msg);
    } finally {
      setIsLoading(false);
    }
  };

  useEffect(() => {
    if (caseId) {
      loadCaseData();
    }
  }, [caseId]);

  // Refresh correction history whenever the officer opens this stage. Applicant
  // responses can arrive while the case page remains open in another stage.
  useEffect(() => {
    if (activeTab !== "corrections" || !caseId) return;
    let cancelled = false;
    void getCaseCompletenessSummary(caseId, "officer").then((summary) => {
      if (!cancelled) setCompletenessSummary(summary);
    }).catch((err: unknown) => {
      if (!cancelled) setActionErrorMessage(err instanceof Error ? err.message : "Unable to load correction history.");
    });
    return () => { cancelled = true; };
  }, [activeTab, caseId]);

  // Assess the submitted proposal against its configured content template.
  const handleRunPropCompleteness = async () => {
    if (!caseId) return;
    setIsActionInProgress(true);
    setActionSuccessMessage(null);
    setActionErrorMessage(null);
    try {
      const res = await assessProposalContent(caseId, "STD-PROP-2026-V1", "1.0", "officer", detail?.proposalSelection?.documentId);
      const summary = await getCaseCompletenessSummary(caseId, "officer");
      setCompletenessSummary(summary);
      setActionSuccessMessage(`Proposal assessment updated: ${res.satisfiedMandatory.length} required sections satisfied.`);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Failed to assess proposal content completeness.";
      setActionErrorMessage(msg);
    } finally {
      setIsActionInProgress(false);
    }
  };

  // Handle Retrying Analysis on an Existing Document Version
  const handleReanalyze = async (doc: CaseDocumentSummaryDto) => {
    if (!detail) return;
    setIsActionInProgress(true);
    setActionSuccessMessage(null);
    setActionErrorMessage(null);

    try {
      const res = await reanalyzeDocument(
        detail.leaseCaseId,
        doc.documentId,
        doc.activeVersionId,
        { executionMode: "ocr", semanticProvider: "gemini", languageMode: "sin+eng" },
        "officer"
      );
      setActionSuccessMessage(
        `Re-analysis initiated successfully. Extracted ${res.candidatesCount} candidate facts.`
      );
      await loadCaseData();
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Document analysis failed.";
      setActionErrorMessage(msg);
    } finally {
      setIsActionInProgress(false);
    }
  };

  // Handle Human Fact Verification
  const handleVerifySubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detail || !selectedField || !selectedField.extractedFactId) return;

    // Find the primary document's analysis id
    const doc = selectedProposalDocument(detail);
    if (!doc?.documentAnalysisId || !doc.latestRunResultId || doc.latestRunState !== "Completed") {
      setActionErrorMessage("No active document analysis found for this case.");
      return;
    }

    setIsActionInProgress(true);
    setActionSuccessMessage(null);
    setActionErrorMessage(null);

    try {
      // Invariant: analysis revision
      const request: VerifyFactApiRequest = {
        documentAnalysisId: doc.documentAnalysisId,
        analysisRunResultId: doc.latestRunResultId,
        extractedFactId: selectedField.extractedFactId,
        expectedAnalysisRevision: doc.documentAnalysisRevision || 1,
        decision: decisionType,
        correctedValue: decisionType === "Correct" ? correctedValue : undefined,
        reason: officerReason || `Officer verified as ${decisionType}`,
      };

      await verifyFact(detail.leaseCaseId, request, "officer");
      setActionSuccessMessage(`Fact ${selectedField.displayName} marked as ${decisionType}.`);
      const nextField = saveAndNext ? detail.fieldInventory.slice(detail.fieldInventory.findIndex(f=>f.factCode===selectedField.factCode)+1).find(f => f.extractedFactId && matchesFactFilter(f.status, "Needs review")) : null;
      setSelectedField(nextField || null);
      setDecisionType("Confirm");
      setCorrectedValue("");
      setOfficerReason("");
      await loadCaseData(true);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Failed to record verification.";
      setActionErrorMessage(msg);
    } finally {
      setIsActionInProgress(false);
    }
  };

  // Handle Publishing Verified Snapshot
  const handlePublishSnapshot = async () => {
    if (!detail) return;
    const doc = selectedProposalDocument(detail);
    if (!doc?.documentAnalysisId || !doc.latestRunResultId || doc.latestRunState !== "Completed") {
      setActionErrorMessage("No active analysis found to publish.");
      return;
    }

    setIsActionInProgress(true);
    setActionSuccessMessage(null);
    setActionErrorMessage(null);

    try {
      await publishSnapshot(
        detail.leaseCaseId,
        {
          documentAnalysisId: doc.documentAnalysisId,
          analysisRunResultId: doc.latestRunResultId,
          expectedAnalysisRevision: doc.documentAnalysisRevision || 1,
          expectedLeaseCaseRevision: detail.revision,
        },
        "officer"
      );
      setActionSuccessMessage("Immutable verified fact snapshot successfully published and linked to case!");
      await loadCaseData();
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Snapshot publication failed.";
      setActionErrorMessage(msg);
    } finally {
      setIsActionInProgress(false);
    }
  };

  // Handle Uploading Supporting Document
  const handleUploadDocument = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detail || !uploadFile) return;

    setIsUploadingDoc(true);
    setActionSuccessMessage(null);
    setActionErrorMessage(null);

    const formData = new FormData();
    formData.append("file", uploadFile);
    formData.append("logicalCategory", uploadCategory);

    try {
      await addSupportingDocument(detail.leaseCaseId, formData, "officer");
      setActionSuccessMessage(`Supporting document ${uploadFile.name} attached successfully.`);
      setUploadFile(null);
      await loadCaseData();
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Failed to attach document.";
      setActionErrorMessage(msg);
    } finally {
      setIsUploadingDoc(false);
    }
  };

  if (isLoading) {
    return (
      <PageLayout
        navigationItems={workflowGovernanceNavItems}
        navigationBasePath={WORKFLOW_GOVERNANCE_BASE}
      >
        <LoadingState message="Loading Case Workspace..." />
      </PageLayout>
    );
  }

  if (error || !detail) {
    return (
      <PageLayout
        navigationItems={workflowGovernanceNavItems}
        navigationBasePath={WORKFLOW_GOVERNANCE_BASE}
      >
        <ErrorMessage
          title="Case Workspace Error"
          message={error || "Case details could not be found."}
        />
      </PageLayout>
    );
  }

  const proposalSnapshot = detail.proposalSelection?.linkedSnapshotMatchesSelection ? detail.snapshot : null;

  const unverifiedFacts = detail.fieldInventory.filter(
    (f) => f.extractedFactId && (f.status === "Extracted" || f.status === "Unavailable")
  );
  // Facts C4 or routing needs that the extractor left empty; offered to the source-backed review below.
  const humanEvidenceCandidates = humanEvidenceFields(detail.fieldInventory);
  const isSnapshotPublishable = unverifiedFacts.length === 0 && detail.fieldInventory.some((f) => ["Confirmed", "Corrected"].includes(f.status));
  const factsComplete = Boolean(proposalSnapshot);
  const completenessComplete = Boolean(completenessSummary?.proposalContent
    && completenessSummary.isProposalContentCurrent
    && completenessSummary.proposalContent.outcome === "Complete"
    && completenessSummary.proposalContent.missingMandatory.length === 0
    && completenessSummary.proposalContent.reviewRequiredMandatory.length === 0);
  const correctionRequests = completenessSummary?.activeCorrectionRequests ?? [];
  const correctionsResolved = Boolean(completenessComplete
    && (completenessSummary?.proposalContent?.missingMandatory.length ?? 0) === 0
    && correctionRequests.every(request => request.status === "AcceptedAwaitingReassessment"));
  const screeningPassed = screeningCanContinue(screeningState) || demoContinue;
  const reviewProgress: CaseReviewProgress = {
    factsComplete,
    completenessComplete,
    correctionRequestsExist: correctionRequests.length > 0,
    correctionsResolved,
    screeningPassed,
  };
  const activeFlowStep: CaseReviewStep = isCaseReviewStep(activeTab) ? activeTab : "facts";
  const planningAvailable = canOpenCaseReviewStep("planning", reviewProgress);
  const applicantName = detail.fieldInventory.find(field => field.factCode === "applicant_name")?.preferredValue
    || detail.fieldInventory.find(field => field.factCode === "applicant_name")?.candidateValue
    || "Not recorded";
  const projectTitle = detail.fieldInventory.find(field => field.factCode === "project_title")?.preferredValue
    || detail.fieldInventory.find(field => field.factCode === "project_title")?.candidateValue
    || detail.purpose || "Proposal under review";
  const runScreening = async () => {
    if (!screeningState) return;
    setScreeningRunning(true); setScreeningError(null); setScreeningNotice(null);
    try {
      const outcome = await runScreeningWithBlockFallback(screeningState, { run: runCaseScreening, get: getCaseScreening });
      setScreeningState(outcome.state); setScreeningNotice(outcome.notice);
    } catch (runError) {
      setScreeningError(`Screening could not be completed. ${runError instanceof Error && runError.message ? runError.message : "Please try again."}`);
    } finally { setScreeningRunning(false); }
  };
  const acknowledgeExtent = async (reason: string) => {
    if (!screeningState) return;
    setAcknowledging(true); setAcknowledgeError(null);
    try { setScreeningState(await acknowledgeExtentDifference(screeningState, reason)); }
    catch (ackError) { setAcknowledgeError(ackError instanceof Error && ackError.message ? ackError.message : "The acknowledgement could not be saved. Only the officer assigned to this case can save it."); }
    finally { setAcknowledging(false); }
  };
  const continueToWorkflow = () => setActiveTab("planning");
  const confirmParcel = async (parcelId: string, reason: string) => {
    setParcelConfirming(true); setParcelConfirmError(null);
    try {
      const link = await confirmParcelLink(caseId, confirmParcelLinkBody(parcelId, reason, parcelLink));
      setParcelLink(link);
      setScreeningState(await getCaseScreening(caseId, undefined, parcelId));
    } catch (confirmError) {
      // A 409 carries C3's own sentence (changed revision, screening already assessed another parcel, C1 unreachable).
      setParcelConfirmError(confirmError instanceof Error && confirmError.message ? confirmError.message : "The parcel could not be confirmed. Please try again.");
    } finally { setParcelConfirming(false); }
  };

  const declareNoParcel = async (reason: string) => {
    setDeclaringNotCovered(true); setDeclareNotCoveredError(null);
    try {
      setParcelLink(await declareNotCovered(caseId, declareNotCoveredBody(reason, parcelLink)));
      setScreeningState(await getCaseScreening(caseId));
    } catch (declareError) {
      setDeclareNotCoveredError(declareError instanceof Error && declareError.message ? declareError.message : "The declaration could not be saved. Only the officer assigned to this case can save it.");
    } finally { setDeclaringNotCovered(false); }
  };

  const continueWithoutScreening = () => { setDemoContinue(true); setActiveTab("planning"); };

  return (
    <PageLayout
      navigationItems={workflowGovernanceNavItems}
      navigationBasePath={WORKFLOW_GOVERNANCE_BASE}
    >
      <div className={styles.workspaceHeader}>
        <div className={styles.headerLeft}>
          <div className={styles.breadcrumb}>
            <Link href="/workflow-governance/cases">← Back to Case Queue</Link>
          </div>
          <h1 className={styles.caseTitle}>Application {detail.applicationReference}</h1>
          {parcelLinkState(parcelLink) === "NotCoveredByC1" && <p data-no-c1-spatial-evidence><strong>{NO_C1_SPATIAL_EVIDENCE_LABEL}</strong>: C1 has no parcel for this proposal (declared by the assigned officer).</p>}
          <strong className={styles.projectTitle}>{projectTitle}</strong>
          <div className={styles.caseMetaRow}>
            <span className={styles.metaItem}><strong>Applicant:</strong> {applicantName}</span>
            <span className={styles.metaItem}>
              <strong>Submitted:</strong> {new Date(detail.createdAt).toLocaleString()}
            </span>
            <span className={styles.metaItem}>
              <strong>Location:</strong> {detail.jurisdictionCode || "Not recorded"}
            </span>
          </div>
        </div>
        <div className={styles.headerRight}>
          <StatusBadge
            tone={
              detail.status === "ApprovedWithConditions" || detail.status === "HandedOff"
                ? "success"
                : detail.status === "InWorkflow"
                ? "primary"
                : "neutral"
            }
          >
            {detail.status}
          </StatusBadge>
          {factsComplete ? (
            <StatusBadge tone="success">Verified Information Saved</StatusBadge>
          ) : (
            <StatusBadge tone="warning">Verify Extracted Facts</StatusBadge>
          )}
        </div>
      </div>

      {detail.proposalSelection?.notice && <p role="status">{detail.proposalSelection.notice}</p>}
      {actionSuccessMessage && (
        <div className={styles.successBanner}>{actionSuccessMessage}</div>
      )}
      {actionErrorMessage && (
        <div className={styles.errorBanner}>{actionErrorMessage}</div>
      )}

      <div className={styles.caseFlowLayout}>
      <nav className={styles.guidedStages} aria-label="Application review stages" aria-orientation="horizontal">
        {caseReviewSteps.map((step, index) => {
          const state = caseReviewStepState(step.id, activeFlowStep, reviewProgress);
          const enabled = canOpenCaseReviewStep(step.id, reviewProgress);
          return <button key={step.id} disabled={!enabled} className={`${styles.stepButton} ${styles[`step_${state}`]}`} aria-current={isActiveCaseReviewStep(activeFlowStep, step.id) ? "step" : undefined} onClick={() => enabled && setActiveTab(step.id)}>
            <span className={styles.stepMarker}>{state === "completed" ? "✓" : state === "locked" ? "🔒" : index + 1}</span>
            <span><strong>{step.label}</strong><small>{step.id === "screening" ? screeningStepSummary(screeningState, demoContinue) : caseReviewStepSummary(step.id, reviewProgress, detail.fieldInventory.length)}</small></span>
          </button>;
        })}
      </nav>
      <main className={styles.stageContent}>
      {activeTab === "planning" && <aside className={styles.stageHelp}>
        <strong>{planningAvailable ? "Generated workflow" : screeningLoading && !screeningState ? "Checking the screening result…" : "Governance screening must be completed before viewing the generated workflow."}</strong>
      </aside>}
      {activeTab === "planning" && planningAvailable && <WorkflowPlanWorkspace caseId={caseId} />}
      {activeTab === "screening" && !canOpenCaseReviewStep("screening", reviewProgress) && <aside className={styles.stageHelp}><strong>Resolve fact verification, completeness review, and outstanding corrections first.</strong></aside>}
      {activeTab === "screening" && canOpenCaseReviewStep("screening", reviewProgress) && (
        <ScreeningResultPanel state={screeningState} loading={screeningLoading} running={screeningRunning} error={screeningError} notice={screeningNotice}
          onRun={() => void runScreening()} onContinue={continueToWorkflow} onParcelSubmit={setScreeningParcelId}
          parcelLink={parcelLink} onDeclareNotCovered={(reason) => void declareNoParcel(reason)} declaringNotCovered={declaringNotCovered} declareNotCoveredError={declareNotCoveredError} onConfirmParcel={(parcelId, reason) => void confirmParcel(parcelId, reason)} onAcknowledgeExtent={(reason) => void acknowledgeExtent(reason)} acknowledging={acknowledging} acknowledgeError={acknowledgeError} confirming={parcelConfirming} confirmError={parcelConfirmError}
          showDemoContinue={isDemoScreeningBypassEnabled()} onDemoContinue={continueWithoutScreening} />
      )}
      {activeTab === "execution" && <WorkflowExecutionWorkspace caseId={caseId} noC1SpatialEvidence={parcelLinkState(parcelLink) === "NotCoveredByC1"} />}
      {activeTab === "fulfillment" && <ProjectFulfillmentWorkspace caseId={caseId} hidePostWorkflow />}
      {/* 17-Field Fact Verification: retained as the canonical persisted review surface. */}
      {activeTab === "evaluation" && <EvaluationWorkspace caseId={caseId} />}
      {activeTab === "facts" && (
        <div className={styles.tabContent}>
          {(() => {
            const proposalDoc = selectedProposalDocument(detail);
            if (proposalDoc?.latestRunState === "Failed") {
              return (
                <div className={styles.errorBanner} style={{ marginBottom: "1.25rem" }}>
                  <strong>Document Intelligence Notice:</strong> Automated OCR / Semantic extraction encountered an issue ({proposalDoc.latestRunFailureCode || "FAILED"}: {proposalDoc.latestRunFailureDescription || "Analysis did not complete"}). The uploaded proposal document remains safely preserved in storage. You can view or download the document, or trigger a re-analysis retry, under the &ldquo;Governed Documents&rdquo; tab.
                </div>
              );
            }
            return null;
          })()}

          <div className={styles.reviewBanner}>
            <div>
              <h3>Verify extracted facts</h3>
              <p>
                Check each value against the proposal PDF. Confirm or correct supported facts, and send missing or unclear information for clarification.
              </p>
              {!detail.canVerifyFacts && <small className={styles.reviewPermission}>Your current case access cannot record extracted-fact decisions. You can still open the proposal PDF.</small>}
              {!detail.canPublishSnapshot && <small className={styles.reviewPermission}>A case- and document-assigned reviewer is required to publish this fact review.</small>}
            </div>
            <div className={styles.publishAction}>
              <Button variant="secondary" onClick={() => {
                setFactFilter("Needs review");
                document.getElementById("fact-inventory")?.scrollIntoView({ behavior: "smooth", block: "start" });
              }}>Verify facts</Button>
              {factsComplete ? (
                <div className={styles.snapshotPublishedBox}>
                  <strong>Verified facts saved</strong>
                  <br />
                  <span>{proposalSnapshot?.publishedFactCount ?? 0} verified facts linked</span>
                </div>
              ) : (
                <Button
                  variant="primary"
                  disabled={!detail.canPublishSnapshot || !isSnapshotPublishable || isActionInProgress}
                  onClick={handlePublishSnapshot}
                >
                  {isActionInProgress ? "Publishing..." : "Publish verified facts"}
                </Button>
              )}
            </div>
          </div>

          {!proposalSnapshot && unverifiedFacts.length > 0 && (
            <div className={styles.unverifiedWarning}>
              Notice: {unverifiedFacts.length} candidate fact(s) are awaiting officer review before snapshot publication can occur.
            </div>
          )}

          <div className={styles.factFilters}><span>Filter facts</span><div role="group" aria-label="Filter facts">{reviewFilters.map(filter=><button type="button" key={filter} aria-pressed={factFilter===filter} onClick={()=>setFactFilter(filter)}>{filter}</button>)}</div></div>
          <p>{detail.fieldInventory.filter(f=>matchesFactFilter(f.status,factFilter)).length} of {detail.fieldInventory.length} facts shown.</p>
          <div className={styles.factTableWrapper} id="fact-inventory">
            <table className={styles.factTable}>
              <thead>
                <tr>
                  <th>Field</th>
                  <th>Extracted value</th>
                  <th>Status</th>
                  <th>Source evidence</th>
                  <th>Review</th>
                </tr>
              </thead>
              <tbody>
                {detail.fieldInventory.filter(row=>matchesFactFilter(row.status,factFilter)).map((row) => {
                  const isExtracted = Boolean(row.extractedFactId);
                  const isVerified = ["Confirmed", "Corrected", "Rejected", "Unsupported", "Verified"].includes(row.status);
                  const isInvestment = row.factCode === "investment_amount" || row.factCode === "investment_currency";
                  const acceptedInvestmentCorrection = isInvestment && (completenessSummary?.activeCorrectionRequests ?? []).some(request => {
                    if (request.status !== "AcceptedAwaitingReassessment" || request.requiredAction !== "ReviseProposal") return false;
                    const identifiers = [request.requiredSectionId, request.friendlyItemName].filter(Boolean).map(value => value!.replace(/[^a-z0-9]/gi, "").toLowerCase());
                    return identifiers.includes(row.factCode.replace(/[^a-z0-9]/gi, "").toLowerCase()) || identifiers.includes(row.displayName.replace(/[^a-z0-9]/gi, "").toLowerCase());
                  });
                  const isNoCandidate = row.status === "NoCandidate";
                  const guidance = factRowGuidance(row);
                  const canRecordFromPdf = guidance.action === "recordFromPdf" && humanEvidenceCandidates.some(field => field.factCode === row.factCode);
                  const requiresInvestmentReview = isInvestment && !acceptedInvestmentCorrection && !["Confirmed", "Corrected", "Verified"].includes(row.status);
                  const canRequestClarification = isNoCandidate || requiresInvestmentReview;
                  const proposalDoc = selectedProposalDocument(detail);
                  const isAnalysisFailed = proposalDoc?.latestRunState === "Failed";
                  const isAnalysisPending = proposalDoc?.latestRunState === "Running" || proposalDoc?.latestRunState === "Requested";

                  return (
                    <tr key={row.factCode} className={styles.factTableRow}>
                      <td className={styles.factCodeCell}>
                        <div className={styles.factName}>{row.displayName}</div>
                      </td>
                      <td className={styles.factValueCell}>
                        {row.preferredValue ? (
                          <div className={styles.preferredVal}>{row.preferredValue}</div>
                        ) : row.candidateValue ? (
                          <div className={styles.candidateVal}>{row.candidateValue}</div>
                        ) : row.status === "Unavailable" ? (
                          <span className={styles.unavailableTag}>
                            {isAnalysisFailed
                              ? "[Unavailable — Analysis Failed, Retry in Documents tab]"
                              : isAnalysisPending
                              ? "[Unavailable — Analysis In Progress]"
                              : "[Unavailable]"}
                          </span>
                        ) : row.status === "NoCandidate" ? (
                          <span className={styles.unavailableTag}>[No Candidate Extracted]</span>
                        ) : row.status === "Missing" ? (
                          <span className={styles.missingTag}>[Evidence-Confirmed Absence / Not Provided]</span>
                        ) : (
                          <span className={styles.missingTag}>[Not Extracted]</span>
                        )}
                        {row.status === "Corrected" && row.candidateValue && (
                          <div className={styles.origSub}>Original: {row.candidateValue}</div>
                        )}
                        {row.status === "Ungrounded" && (
                          <div style={{ fontSize: "0.75rem", color: "#d97706", fontWeight: 600, marginTop: "0.25rem" }}>
                            [Ungrounded — Citation Unverified in OCR]
                          </div>
                        )}
                      </td>
                      <td>
                        <StatusBadge
                          tone={
                            acceptedInvestmentCorrection || row.status === "Confirmed" || row.status === "Verified"
                              ? "success"
                              : row.status === "Corrected"
                              ? "primary"
                              : row.status === "Rejected" || row.status === "Unsupported"
                              ? "danger"
                              : row.status === "Extracted"
                              ? "neutral"
                              : row.status === "Ungrounded"
                              ? "warning"
                              : "neutral"
                          }
                        >
                          {acceptedInvestmentCorrection ? "Resolved" : row.status === "Ungrounded"
                            ? "Ungrounded Candidate"
                            : row.status === "NoCandidate"
                            ? "No Candidate"
                            : row.status}
                        </StatusBadge>
                        {requiresInvestmentReview && <p className={styles.investmentGuidance}>{row.factCode === "investment_amount" ? "Confirm the investment amount using the proposal, or request clarification from the applicant." : "Confirm the investment currency using the proposal, or request clarification from the applicant."}</p>}
                        {guidance.line && <p className={styles.rowReason}>{guidance.line}</p>}
                        {acceptedInvestmentCorrection && <p className={styles.investmentResolved}>Applicant correction accepted.</p>}
                      </td>
                      <td className={styles.groundingCell}>
                        {row.sourceKind === "HumanDocumentEvidence" && <p>Human document evidence (page {row.pageNumber}); no machine candidate or confidence is asserted.</p>}
                        {row.confidenceScore !== null && row.confidenceScore !== undefined ? (
                          <div className={styles.confidenceScore}>
                            Machine confidence: {Math.round(row.confidenceScore * 100)}%
                            {row.pageNumber ? ` (Page ${row.pageNumber})` : ""}
                          </div>
                        ) : null}
                        {row.evidenceQuote ? (
                          <blockquote className={styles.evidenceQuote}>
                            &ldquo;{row.evidenceQuote}&rdquo;
                          </blockquote>
                        ) : (
                          <span className={styles.noEvidence}>No quote available</span>
                        )}
                        {row.status === "Ungrounded" && (
                          <div style={{ color: "#b45309", fontSize: "0.7rem", marginTop: "0.25rem" }}>
                            ⚠️ Proposed by model; character match against OCR transcript failed. Check document manually.
                          </div>
                        )}
                      </td>
                      <td className={styles.actionCell}>
                        <div className={styles.factActions}>
                        {isExtracted && !proposalSnapshot && (
                          <Button
                            variant="primary"
                            disabled={!detail.canVerifyFacts || isVerified}
                            onClick={() => {
                              setSelectedField(row);
                              setDecisionType(row.status === "Corrected" ? "Correct" : "Confirm");
                              setCorrectedValue(row.preferredValue || row.candidateValue || "");
                              setOfficerReason(row.officerReason || "");
                            }}
                          >
                            {isVerified ? "Saved" : "Verify fact"}
                          </Button>
                        )}
                        {!isExtracted && (!proposalSnapshot || !isVerified) && <Button variant="secondary" onClick={() => {
                          setSelectedField(row);
                          setDecisionType("Confirm");
                          setCorrectedValue(row.preferredValue || row.candidateValue || "");
                          setOfficerReason("");
                        }}>{guidance.action === "compareWithPdf" ? "Compare with PDF" : "Open PDF"}</Button>}
                        {guidance.action === "rerun" && selectedProposalDocument(detail) && (
                          <Button variant="secondary" disabled={isActionInProgress} onClick={() => void handleReanalyze(selectedProposalDocument(detail)!)}>
                            {isActionInProgress ? "Running..." : "Re-run analysis"}
                          </Button>
                        )}
                        {canRecordFromPdf && (
                          <Button variant="secondary" onClick={() => document.getElementById("human-evidence-workspace")?.scrollIntoView({ behavior: "smooth", block: "start" })}>Record from PDF</Button>
                        )}
                        {canRequestClarification && <Button variant="ghost" onClick={() => setActiveTab("completeness")}>Request clarification</Button>}
                        {proposalSnapshot && isVerified && (
                          <><span className={styles.lockedText}>Locked in snapshot</span><button type="button" onClick={()=>setSelectedField(row)}>View reviewed source</button></>
                        )}
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>

          {humanEvidenceCandidates.length > 0 && detail.proposalSelection?.documentId && (
            <div id="human-evidence-workspace">
              <HumanEvidenceWorkspace
                caseId={caseId}
                documentId={detail.proposalSelection.documentId}
                caseRevision={detail.revision}
                linkedSnapshotId={detail.currentVerifiedFactSnapshotId}
                fields={humanEvidenceCandidates}
                onLinked={() => void loadCaseData(true)}
              />
            </div>
          )}
        </div>
      )}

      {/* TAB 2: Governed Documents & Re-analysis */}
      {activeTab === "documents" && (
        <div className={styles.tabContent}>
          <div className={styles.documentsHeader}>
            <div>
              <h3>Governed Documents & Re-analysis Pipeline</h3>
              <p>
                Immutable document versions with SHA-256 provenance. Re-running analysis preserves this case and version history.
              </p>
            </div>
          </div>

          <div className={styles.docTableWrapper}>
            <table className={styles.factTable}>
              <thead>
                <tr>
                  <th>Category</th>
                  <th>Original Filename</th>
                  <th>Version</th>
                  <th>Size</th>
                  <th>Checksum (SHA-256)</th>
                  <th>Analysis Status</th>
                  <th>Candidates</th>
                  <th>Action</th>
                </tr>
              </thead>
              <tbody>
                {detail.documents.map((doc) => (
                  <tr key={doc.documentId}>
                    <td>
                      <strong>{doc.logicalCategory}</strong>
                    </td>
                    <td>{doc.originalFileName}</td>
                    <td>v{doc.versionNumber}</td>
                    <td>{(doc.fileSizeBytes / 1024).toFixed(1)} KB</td>
                    <td className={styles.checksumCell}>
                      <code>{doc.checksumValue ? `${doc.checksumValue.slice(0, 12)}…` : "N/A"}</code>
                    </td>
                    <td>
                      <StatusBadge
                        tone={
                          doc.latestRunState === "Completed"
                            ? "success"
                            : doc.latestRunState === "Failed"
                            ? "danger"
                            : "neutral"
                        }
                      >
                        {doc.latestRunState || "Not Run"}
                      </StatusBadge>
                      {doc.latestRunState === "Failed" && (
                        <div style={{ fontSize: "0.75rem", color: "#b91c1c", marginTop: "0.35rem", maxWidth: "220px", wordBreak: "break-word" }}>
                          <strong>{doc.latestRunFailureCode || "ERROR"}:</strong> {doc.latestRunFailureDescription || "Analysis did not complete"}
                        </div>
                      )}
                      <details><summary>{doc.analysisRunCount} analysis run{doc.analysisRunCount===1?"":"s"}</summary>
                        {(doc.analysisRuns||[]).map(run=><div key={run.analysisRunId} style={{marginTop:".5rem"}}><strong>Run {run.runNumber}{run.isCurrent?" · Current":""}</strong><br/>{run.state} · {run.modelProvider} {run.modelName} {run.modelVersion}<br/>{run.completedAt?new Date(run.completedAt).toLocaleString():new Date(run.requestedAt).toLocaleString()}{run.failureDescription&&<><br/><span>{run.failureDescription}</span></>}<br/><button type="button" onClick={()=>{setSelectedAnalysisRunId(run.analysisRunId);void loadCaseData(false,run.analysisRunId);setActiveTab("facts")}}>Inspect persisted facts and evidence</button></div>)}
                      </details>
                      <details><summary>Version history</summary>{(doc.versions||[]).map(version=><div key={version.versionId} style={{marginTop:".5rem"}}><strong>v{version.versionNumber}{version.isActive?" · Active":""}</strong><br/>{version.originalFileName} · {version.state}<br/>{new Date(version.submittedAt).toLocaleString()}</div>)}</details>
                    </td>
                    <td>{doc.latestRunCandidatesCount} facts</td>
                    <td className={styles.actionCell}>
                      <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                        <Button
                          variant="secondary"
                          disabled={downloadingDocId === doc.documentId}
                          onClick={() => handleDownload(doc)}
                        >
                          {downloadingDocId === doc.documentId ? "Downloading..." : "View / Download"}
                        </Button>
                        <Button
                          variant="secondary"
                          disabled={isActionInProgress}
                          onClick={() => handleReanalyze(doc)}
                        >
                          {isActionInProgress ? "Running..." : "Retry Analysis"}
                        </Button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          {/* Attach Supporting Document Section */}
          <div className={styles.uploadSection}>
            <h4>Attach a New Governed Document</h4>
            <p>Select Proposal to intake a separate proposal document on this case. This does not reclassify existing documents or copy their analysis, verification or snapshots. Run analysis on the new document after upload.</p>
            <form onSubmit={handleUploadDocument} className={styles.uploadForm}>
              <div className={styles.formGroup}>
                <label>Document Category</label>
                <select
                  value={uploadCategory}
                  onChange={(e) => setUploadCategory(e.target.value)}
                  className={styles.selectInput}
                >
                  <option value="SupportingDocument">Supporting Document</option>
                  <option value="Proposal">Proposal — new document, separate review</option>
                  <option value="SurveyPlan">Survey Plan</option>
                  <option value="NationalIdentityCard">National Identity Card (NIC)</option>
                  <option value="EnvironmentalClearance">Environmental Clearance</option>
                  <option value="ValuationReport">Valuation Report</option>
                </select>
              </div>

              <div className={styles.formGroup}>
                <label htmlFor={fileInputId}>Select File (PDF, PNG, JPG)</label>
                <input
                  id={fileInputId}
                  type="file"
                  accept=".pdf,.png,.jpg,.jpeg"
                  onChange={(e) => setUploadFile(e.target.files?.[0] || null)}
                  className={styles.fileInput}
                />
              </div>

              <Button
                variant="primary"
                type="submit"
                disabled={!uploadFile || isUploadingDoc}
              >
                {isUploadingDoc ? "Attaching..." : "Attach Document"}
              </Button>
            </form>
          </div>
        </div>
      )}

      {/* TAB: Dual Completeness & Corrections Flow */}
      {activeTab === "completeness" && (
        <div className={styles.tabContent}>
          <div className={styles.completenessContainer}>
            {/* Staleness Banner */}
            {completenessSummary &&
              assessmentState(completenessSummary.proposalContent, completenessSummary.isProposalContentCurrent) === "Stale" && (
                <div className={styles.stalenessAlert}>
                  <div className={styles.stalenessText}>
                    <strong>Stale Assessment Detected</strong>
                    The submitted proposal has changed since it was assessed. Reassess it before continuing.
                  </div>
                  <div style={{ display: "flex", gap: "0.5rem" }}>
                    {!completenessSummary.isProposalContentCurrent && (
                      <Button
                        variant="secondary"
                        disabled={isActionInProgress}
                        onClick={handleRunPropCompleteness}
                      >
                        Reassess proposal
                      </Button>
                    )}
                  </div>
                </div>
              )}

            <TemplateCompletenessReview caseId={caseId} documentId={detail.proposalSelection?.documentId} versionId={detail.proposalSelection?.versionId} assessmentId={completenessSummary?.proposalContent?.id} corrections={completenessSummary?.activeCorrectionRequests ?? []} noCandidateFacts={detail.fieldInventory.filter((field) => field.status === "NoCandidate")} onChanged={async () => { await handleRunPropCompleteness(); await loadCaseData(true); }} />
            {/* Proposal assessment */}
            <div className={styles.completenessColumns}>
              <div className={styles.checkCard}>
                <div className={styles.checkCardHeader}>
                  <div className={styles.checkTitleArea}>
                    <h3>Proposal content review</h3>
                    <p>Review the information provided in the submitted proposal.</p>
                  </div>
                  <div>
                    {completenessSummary?.proposalContent ? (
                      <StatusBadge
                        tone={
                          completenessSummary.proposalContent.outcome === "Complete" && completenessSummary.proposalContent.isConfirmed && completenessSummary.isProposalContentCurrent
                            ? "success"
                            : completenessSummary.proposalContent.outcome !== "Incomplete"
                            ? "warning"
                            : "danger"
                        }
                      >
                        {completenessSummary.proposalContent.outcome}
                      </StatusBadge>
                    ) : (
                      <StatusBadge tone="neutral">{completenessSummary?.proposalTemplateConfigured ? "Not assessed" : "Requirements not configured"}</StatusBadge>
                    )}
                  </div>
                </div>

                <div className={styles.assessmentActions}>
                  <div className={styles.checkMetrics}>
                    <div className={styles.metricItem}>
                      <span>Current resolved / satisfied</span>
                      <strong style={{ color: "#10b981" }}>
                        {completenessSummary?.proposalContent?.satisfiedMandatory.length || 0}
                      </strong>
                    </div>
                    <div className={styles.metricItem}>
                      <span>Missing</span>
                      <strong style={{ color: (completenessSummary?.proposalContent?.missingMandatory.length || 0) > 0 ? "#b91c1c" : "#10b981" }}>
                        {completenessSummary?.proposalContent?.missingMandatory.length || 0}
                      </strong>
                    </div>
                    <div className={styles.metricItem}>
                      <span>Review Req</span>
                      <strong style={{ color: (completenessSummary?.proposalContent?.reviewRequiredMandatory.length || 0) > 0 ? "#d97706" : "#4b5563" }}>
                        {completenessSummary?.proposalContent?.reviewRequiredMandatory.length || 0}
                      </strong>
                    </div>
                  </div>
                  <Button
                    variant="secondary"
                    disabled={isActionInProgress}
                    onClick={handleRunPropCompleteness}
                  >
                    {isActionInProgress ? "Assessing..." : "Assess proposal"}
                  </Button>
                </div>

                {completenessSummary?.proposalContent?.explanations &&
                  completenessSummary.proposalContent.explanations.length > 0 && (
                    <div className={styles.explanationBox}>
                      <details><summary>Assessment explanations</summary>
                      <ul>
                        {completenessSummary.proposalContent.explanations.map((exp, idx) => (
                          <li key={idx}>{exp}</li>
                        ))}
                      </ul>
                      </details>
                    </div>
                  )}

              </div>
            </div>
          </div>
        </div>
      )}

      {activeTab === "corrections" && (
        <div className={styles.tabContent}>
          <div className={styles.completenessContainer}>
            <div>
              <div className={styles.correctionsHeader}>
                <div>
                  <h3>Applicant corrections</h3>
                  <p style={{ margin: "0.25rem 0 0 0", fontSize: "0.85rem", color: "var(--color-muted)" }}>
                    Track the correction package, applicant responses, and your review decisions.
                  </p>
                  {completenessSummary?.activeCorrectionRequests?.length ? <p><strong>Package status:</strong> {correctionPackageStatus(completenessSummary.activeCorrectionRequests)}</p> : null}
                </div>
              </div>

              <div style={{ marginTop: "1rem" }}>
                {completenessSummary?.activeCorrectionRequests &&
                completenessSummary.activeCorrectionRequests.length > 0 ? (
                  <div className={styles.correctionsList}>
                    {completenessSummary.activeCorrectionRequests.map((req) => (
                      <div
                        key={req.id}
                        className={`${styles.correctionItem} ${
                          req.status === "Pending"
                            ? styles.correctionItemPending
                            : styles.correctionItemFulfilled
                        }`}
                      >
                        <div className={styles.correctionItemDetails}>
                          <div className={styles.correctionTitleRow}><h4>{req.friendlyItemName || req.requiredSectionId || req.requiredClassificationCode || "Correction item"}</h4>
                          <StatusBadge tone={req.status === "AcceptedAwaitingReassessment" ? "success" : "warning"}>
                            {applicantCorrectionStatus(req.status)}
                          </StatusBadge>
                          </div>
                          <div className={styles.correctionFields}>
                            {req.originalValue && <div><h5>Original information</h5><p>{req.originalValue}</p></div>}
                            <div><h5>Why more information was requested</h5><p>{req.issue || "The required information was missing or unclear."}</p></div>
                            <div><h5>Officer request</h5><p>{req.officerInstructions}</p></div>
                            {req.applicantResponse && <div><h5>Applicant response</h5><p>{req.applicantResponse}</p></div>}
                            {req.respondedAttachmentFileName && <div><h5>Supporting file</h5><p>{req.respondedAttachmentFileName}</p>{req.respondedDocumentId && req.respondedDocumentVersionId && <Button variant="secondary" onClick={() => void downloadCaseDocument(caseId, req.respondedDocumentId!, req.respondedDocumentVersionId!, req.respondedAttachmentFileName!, "officer")}>View attachment</Button>}</div>}
                          </div>
                          <div className={styles.correctionMeta}><strong>Requested:</strong> {new Date(req.createdAtUtc).toLocaleDateString()}{req.dueDateUtc && <> <span>·</span> <strong>Due:</strong> {new Date(req.dueDateUtc).toLocaleDateString()}</>}{req.respondedAtUtc && <> <span>·</span> <strong>Responded:</strong> {new Date(req.respondedAtUtc).toLocaleDateString()}</>}</div>
                          {req.status === "SubmittedAwaitingReview" && (
                            <div>
                              <input aria-label="Review reason" placeholder="Officer review reason" value={reviewReasons[req.id] || ""}
                                onChange={(e) => setReviewReasons({ ...reviewReasons, [req.id]: e.target.value })} />
                              <Button disabled={isActionInProgress} onClick={() => handleReviewCorrection(req, true)}>Accept</Button>
                              <Button disabled={isActionInProgress || !reviewReasons[req.id]?.trim()} onClick={() => handleReviewCorrection(req, false)}>Reject</Button>
                            </div>
                          )}
                        </div>
                      </div>
                    ))}
                  </div>
                ) : (
                  <div style={{ padding: "1.5rem", background: "#f8fafc", borderRadius: "8px", textAlign: "center", color: "#64748b", fontSize: "0.875rem" }}>
                    No correction requests are recorded for this case.
                  </div>
                )}
              </div>
            </div>
          </div>
        </div>
      )}

      </main>
      </div>

      {/* Verification Modal / Drawer */}
      {selectedField && (
        <div className={styles.modalBackdrop}>
          <section className={`${styles.modalCard} ${styles.reviewDialog}`} role="dialog" aria-modal="true" aria-labelledby="fact-review-title">
            <header className={styles.reviewDialogHeader}>
              <div>
                <span className={styles.modalKicker}>{selectedField.extractedFactId ? "Fact verification" : "Proposal source"}</span>
                <h3 id="fact-review-title">{selectedField.extractedFactId ? "Verify fact" : "Review source"}: {selectedField.displayName}</h3>
                <p>Compare the proposal value with the original PDF page before recording a decision.</p>
              </div>
              <button type="button" className={styles.modalClose} aria-label="Close fact review" onClick={() => setSelectedField(null)}>×</button>
            </header>

            <ProposalEvidenceViewer caseId={caseId} documentId={detail.proposalSelection?.documentId} versionId={detail.proposalSelection?.versionId} pageNumber={selectedField.pageNumber} />
            {selectedField.extractedFactId && !proposalSnapshot ? <form onSubmit={handleVerifySubmit} className={styles.verifyForm}>
              <label><input type="checkbox" checked={saveAndNext} onChange={e=>setSaveAndNext(e.target.checked)} /> Save & Next: open the next outstanding fact after this review is saved</label>
              <div className={styles.modalFieldGroup}>
                <label>Extracted Candidate Value</label>
                <div className={styles.candidateDisplay}>
                  {selectedField.candidateValue || "[No candidate extracted]"}
                </div>
              </div>

              {selectedField.evidenceQuote && (
                <div className={styles.modalFieldGroup}>
                  <label>Evidence Grounding (Page {selectedField.pageNumber || 1})</label>
                  <blockquote className={styles.modalEvidence}>
                    &ldquo;{selectedField.evidenceQuote}&rdquo;
                  </blockquote>
                </div>
              )}

              <div className={styles.modalFieldGroup}>
                <label>Officer Decision</label>
                <div className={styles.radioGroup}>
                  <label className={styles.radioOption}>
                    <input
                      type="radio"
                      name="decision"
                      value="Confirm"
                      checked={decisionType === "Confirm"}
                      onChange={() => setDecisionType("Confirm")}
                    />
                    <span>Confirm Candidate Value</span>
                  </label>
                  <label className={styles.radioOption}>
                    <input
                      type="radio"
                      name="decision"
                      value="Correct"
                      checked={decisionType === "Correct"}
                      onChange={() => setDecisionType("Correct")}
                    />
                    <span>Correct Extracted Value</span>
                  </label>
                  <label className={styles.radioOption}>
                    <input
                      type="radio"
                      name="decision"
                      value="MarkUnsupported"
                      checked={decisionType === "MarkUnsupported"}
                      onChange={() => setDecisionType("MarkUnsupported")}
                    />
                    <span>Mark Unsupported / Reject</span>
                  </label>
                </div>
              </div>

              {decisionType === "Correct" && (
                <div className={styles.modalFieldGroup}>
                  <label>Corrected Value *</label>
                  <input
                    type="text"
                    required
                    value={correctedValue}
                    onChange={(e) => setCorrectedValue(e.target.value)}
                    className={styles.textInput}
                    placeholder="Enter accurate verified fact value"
                  />
                </div>
              )}

              <div className={styles.modalFieldGroup}>
                <label>Officer Audit Note / Reason</label>
                <textarea
                  value={officerReason}
                  onChange={(e) => setOfficerReason(e.target.value)}
                  className={styles.textareaInput}
                  placeholder="Provide audit rationale for verification decision"
                  rows={2}
                />
              </div>

              <div className={styles.modalActions}>
                <Button
                  variant="secondary"
                  type="button"
                  onClick={() => setSelectedField(null)}
                >
                  Cancel
                </Button>
                <Button
                  variant="primary"
                  type="submit"
                  disabled={isActionInProgress}
                >
                  {isActionInProgress ? "Saving..." : "Save review"}
                </Button>
              </div>
            </form> : !selectedField.extractedFactId ? <div className={styles.sourceReviewNote}>
              <strong>{selectedField.status === "Ungrounded" ? "This candidate is not ready for fact confirmation." : "No extracted value is available to confirm."}</strong>
              <p>{selectedField.status === "Ungrounded" ? "The value was not safely matched to source text, so it cannot be confirmed as an extracted fact. Check the PDF; if the information is missing or unclear, add it to the completeness correction package." : "Review the proposal PDF. If required information is absent or unclear, use Request clarification in the fact list."}</p>
              <Button variant="secondary" onClick={() => setSelectedField(null)}>Close</Button>
            </div> : <div className={styles.sourceReviewNote}>
              <p>This fact belongs to the published snapshot. Evidence viewing does not revise its review.</p>
              <Button variant="secondary" onClick={() => setSelectedField(null)}>Close reviewed source</Button>
            </div>}
          </section>
        </div>
      )}

    </PageLayout>
  );
}