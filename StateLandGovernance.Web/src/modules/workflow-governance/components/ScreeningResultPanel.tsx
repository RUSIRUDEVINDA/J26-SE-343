"use client";

import { useState, type FormEvent } from "react";
import { Button } from "@/shared/components/Button";
import { StatusBadge } from "@/shared/components/StatusBadge";
import type { CaseScreeningState } from "../types/caseScreening";
import { groupMissingInputs } from "../services/screeningMissingInputs";
import { screeningView } from "../services/screeningView";
import { parseParcelId } from "../services/screeningParcel";
import { formatConfirmedAt, NO_C1_SPATIAL_EVIDENCE_LABEL, notCoveredReasonProblem, parcelLinkReasonProblem, parcelLinkState, PARCEL_LINK_REASON_MAX, type ParcelLinkState } from "../services/parcelLinkApi";
import { ScreeningDecisionNotice } from "./ScreeningDecisionNotice";
import styles from "./ScreeningResultPanel.module.css";

/**
 * Shows C3's own screening state for a case: not run, blocked (with who must supply each missing input),
 * cleared, or needs review. It renders what the server returned and nothing else.
 * It only reads props, so the page decides when to fetch and run.
 */
export type ScreeningResultPanelProps = {
  state: CaseScreeningState | null;
  loading: boolean;
  running: boolean;
  /** A failure from the server (not a 409), shown as an alert. */
  error: string | null;
  /** A plain line about the last run, such as "not run because inputs are missing". */
  notice: string | null;
  onRun: () => void;
  onContinue: () => void;
  /** True only when the local development flag is on. */
  showDemoContinue: boolean;
  onDemoContinue: () => void;
  /** When given, an officer can name the C1 parcel here if the case has none yet. Called only with a valid parcel GUID. */
  onParcelSubmit?: (parcelId: string) => void;
  /** The officer-confirmed parcel link, when the page has loaded it. */
  parcelLink?: ParcelLinkState | null;
  /** Called with the proposed parcel and the officer's reason. The page sends it to C3; only C3 can make the link authoritative. */
  onConfirmParcel?: (parcelId: string, reason: string) => void;
  confirming?: boolean;
  /** A plain message from C3 when the confirmation was refused, for example a changed revision. */
  confirmError?: string | null;
  /** Declares that C1 has no parcel for this proposal (assigned officer only). When absent, the action is not shown. */
  onDeclareNotCovered?: (reason: string) => void;
  declaringNotCovered?: boolean;
  declareNotCoveredError?: string | null;
  /** Saves an extent acknowledgement (assigned officer only). When absent, the form is not shown. */
  onAcknowledgeExtent?: (reason: string) => void;
  acknowledging?: boolean;
  acknowledgeError?: string | null;
};

const tabs = [
  { id: "Summary", label: "Summary", dimension: null },
  { id: "Regulatory", label: "Regulatory", dimension: "Regulatory" },
  { id: "Conflict", label: "Conflict", dimension: "Conflict" },
  { id: "EarlyGovernance", label: "Early governance", dimension: "EarlyGovernance" },
] as const;

type TabId = (typeof tabs)[number]["id"];

export function ScreeningResultPanel(props: ScreeningResultPanelProps) {
  const { state, loading, running, error, notice, onRun, onContinue, showDemoContinue, onDemoContinue, onParcelSubmit,
    parcelLink, onConfirmParcel, confirming, confirmError, onDeclareNotCovered, declaringNotCovered, declareNotCoveredError, onAcknowledgeExtent, acknowledging, acknowledgeError } = props;
  const [linkReason, setLinkReason] = useState("");
  const [linkReasonError, setLinkReasonError] = useState<string | null>(null);
  const submitConfirm = (event: FormEvent) => {
    event.preventDefault();
    const problem = parcelLinkReasonProblem(linkReason);
    if (problem) { setLinkReasonError(problem); return; }
    if (!state?.parcelId) return;
    setLinkReasonError(null); onConfirmParcel?.(state.parcelId, linkReason.trim());
  };
  const [notCoveredReason, setNotCoveredReason] = useState("");
  const [notCoveredProblem, setNotCoveredProblem] = useState<string | null>(null);
  const linkState = parcelLinkState(parcelLink);
  const submitNotCovered = (event: FormEvent) => {
    event.preventDefault();
    const problem = notCoveredReasonProblem(notCoveredReason);
    if (problem) { setNotCoveredProblem(problem); return; }
    setNotCoveredProblem(null); onDeclareNotCovered?.(notCoveredReason.trim());
  };
  const [tab, setTab] = useState<TabId>("Summary");
  const [parcelText, setParcelText] = useState("");
  const [parcelError, setParcelError] = useState<string | null>(null);
  const submitParcel = (event: FormEvent) => {
    event.preventDefault();
    const parcel = parseParcelId(parcelText);
    if (!parcel) { setParcelError("Enter the parcel ID as a UUID, for example 8-4-4-4-12 hexadecimal characters."); return; }
    setParcelError(null); onParcelSubmit?.(parcel);
  };
  const view = screeningView(state);
  const groups = groupMissingInputs(state?.missingInputs);
  const assessment = state?.latestAssessment?.assessment;
  const activeTab = tabs.find((candidate) => candidate.id === tab) ?? tabs[0];
  const notAssessedByItem = new Map((state?.decision?.notAssessed ?? []).map((line) => { const at = line.indexOf(": "); return at < 0 ? [line, line] as const : [line.slice(0, at), line.slice(at + 2)] as const; }));
  const findings = (assessment?.consolidatedFindings ?? []).filter((finding) => !activeTab.dimension || finding.dimension === activeTab.dimension);
  const canRun = Boolean(state?.verifiedFactSnapshotId) && !running && !loading;

  return (
    <section className={styles.panel} aria-label="Governance screening">
      <header className={styles.header}>
        <div>
          <h2>Governance screening</h2>
          <p>The result below is the one C3 has recorded for this case. Nothing is assumed.</p>
        </div>
        <Button variant="primary" onClick={onRun} disabled={!canRun}>{running ? "Running screening…" : "Run screening"}</Button>
      </header>

      {loading && !state && <p role="status" className={styles.muted}>Loading the screening state…</p>}
      {running && <p role="status" aria-live="polite" className={styles.progress} data-screening-progress="true">Screening in progress, please wait. This can take a short while; the result appears here when it is ready.</p>}
      {error && <p role="alert" className={styles.error}>{error}</p>}
      {notice && <p role="status" className={styles.notice}>{notice}</p>}
      {state && !state.verifiedFactSnapshotId && <p className={styles.notice}>There is no verified fact snapshot yet, so screening cannot run. Finish fact verification first.</p>}

      {state && !state.parcelId && onParcelSubmit && (
        <form className={styles.parcelForm} onSubmit={submitParcel} aria-label="C1 parcel for this case">
          <label htmlFor="screening-parcel-id">C1 parcel ID for this case</label>
          <div className={styles.parcelRow}>
            <input id="screening-parcel-id" type="text" value={parcelText} onChange={(event) => setParcelText(event.target.value)}
              placeholder="Parcel UUID" autoComplete="off" spellCheck={false} disabled={running} aria-invalid={parcelError ? true : undefined} />
            <Button type="submit" variant="secondary" disabled={running || loading}>Use this parcel</Button>
          </div>
          {parcelError && <small role="alert" className={styles.parcelError}>{parcelError}</small>}
          <small className={styles.muted}>A parcel typed here is not proof that it belongs to this case; screening still lists what C1 and C4 cannot confirm.</small>
        </form>
      )}

      {(linkState === "NotCoveredByC1" || linkState === "NotCoveredStale") && parcelLink?.notCovered && (
        <section className={styles.parcelLink} aria-label={NO_C1_SPATIAL_EVIDENCE_LABEL} data-parcel-link={linkState === "NotCoveredByC1" ? "not-covered" : "not-covered-stale"}>
          <strong>{NO_C1_SPATIAL_EVIDENCE_LABEL}</strong>
          <p>The assigned officer declared that C1 has no parcel for this proposal. Spatial rules are assessed without C1 data and stay as missing information.</p>
          <small className={styles.muted}>Declared by officer {parcelLink.notCovered.declaredByActorId} on {formatConfirmedAt(parcelLink.notCovered.declaredAtUtc)}.</small>
          <small className={styles.muted}>Reason: {parcelLink.notCovered.reason}</small>
          {linkState === "NotCoveredStale" && <small role="alert" className={styles.parcelError}>The verified facts changed after this declaration. Declare it again for the current facts, or confirm a C1 parcel.</small>}
        </section>
      )}

      {onDeclareNotCovered && linkState !== "NotCoveredByC1" && !(state?.parcelId && state.parcelConfirmed) && (
        <form className={styles.parcelForm} onSubmit={submitNotCovered} aria-label="C1 has no parcel for this proposal" data-parcel-link="declare-not-covered">
          <strong>C1 has no parcel for this proposal</strong>
          <label htmlFor="not-covered-reason">Why does C1 hold no parcel for this proposal?</label>
          <textarea id="not-covered-reason" value={notCoveredReason} onChange={(event) => setNotCoveredReason(event.target.value)} rows={2}
            maxLength={PARCEL_LINK_REASON_MAX} disabled={declaringNotCovered || running} aria-invalid={notCoveredProblem ? true : undefined} />
          {notCoveredProblem && <small role="alert" className={styles.parcelError}>{notCoveredProblem}</small>}
          {declareNotCoveredError && <small role="alert" className={styles.parcelError}>{declareNotCoveredError}</small>}
          <div className={styles.parcelRow}>
            <Button type="submit" variant="secondary" disabled={declaringNotCovered || running || loading}>{declaringNotCovered ? "Saving…" : "C1 has no parcel for this proposal"}</Button>
          </div>
          <small className={styles.muted}>Recorded with your name and the reason, tied to the current verified facts. Screening then uses only the verified facts; spatial inputs stay missing.</small>
        </form>
      )}

      {state?.parcelId && state.parcelConfirmed && parcelLink?.active && (
        <section className={styles.parcelLink} aria-label="Confirmed parcel" data-parcel-link="confirmed">
          <strong>Parcel confirmed for this case</strong>
          <p className={styles.mono}>{parcelLink.active.parcelId}</p>
          <small className={styles.muted}>Confirmed by officer {parcelLink.active.confirmedByActorId} on {formatConfirmedAt(parcelLink.active.confirmedAtUtc)}.</small>
          <small className={styles.muted}>Reason: {parcelLink.active.reason}</small>
        </section>
      )}

      {state?.parcelId && !state.parcelConfirmed && onConfirmParcel && (
        <form className={styles.parcelForm} onSubmit={submitConfirm} aria-label="Confirm the parcel for this case" data-parcel-link="proposed">
          <strong>Proposed parcel (not confirmed)</strong>
          <p className={styles.mono}>{state.parcelId}</p>
          <label htmlFor="parcel-link-reason">Why does this parcel belong to this case?</label>
          <textarea id="parcel-link-reason" value={linkReason} onChange={(event) => setLinkReason(event.target.value)} rows={2}
            maxLength={PARCEL_LINK_REASON_MAX} disabled={confirming || running} aria-invalid={linkReasonError ? true : undefined} />
          {linkReasonError && <small role="alert" className={styles.parcelError}>{linkReasonError}</small>}
          {confirmError && <small role="alert" className={styles.parcelError}>{confirmError}</small>}
          <div className={styles.parcelRow}>
            <Button type="submit" variant="secondary" disabled={confirming || running || loading}>{confirming ? "Confirming…" : "Confirm this parcel for the case"}</Button>
          </div>
          <small className={styles.muted}>Until the assigned officer confirms it, screening cannot treat this parcel as belonging to the case.</small>
        </form>
      )}

      {state?.isDevelopmentSpatialMock && (
        <aside className={styles.demoBanner}>
          <strong>Demonstration spatial input.</strong> {state.spatialProvenanceLabel ?? "This case uses development parcel data, not a real C1 parcel."}
        </aside>
      )}

      <ScreeningDecisionNotice state={state} onAcknowledge={onAcknowledgeExtent} acknowledging={acknowledging} acknowledgeError={acknowledgeError} />

      {view && (
        <div className={`${styles.result} ${styles[view.tone]}`} data-screening-state={view.kind}>
          <div className={styles.resultHeading}>
            <h3>{view.title}</h3>
            <StatusBadge tone={view.tone === "danger" ? "danger" : view.tone === "success" ? "success" : view.tone === "warning" ? "warning" : "neutral"}>
              {view.overallStatus ?? labelForKind(view.kind)}
            </StatusBadge>
          </div>
          <p>{view.summary}</p>
        </div>
      )}

      {groups.length > 0 && (
        <section className={styles.missing} aria-label="Missing inputs">
          <h3>Missing inputs ({groups.reduce((total, group) => total + group.items.length, 0)})</h3>
          {groups.map((group) => (
            <div key={group.owner} className={styles.group} data-owner={group.owner}>
              <h4>Needed from: {group.label}</h4>
              <ul>
                {group.items.map((item, index) => (
                  <li key={`${group.owner}-${index}`}>
                    <strong>{item.title}</strong>
                    <span>{item.whatToDo}</span>
                    {item.original && <small>Server detail: {item.original}</small>}
                  </li>
                ))}
              </ul>
            </div>
          ))}
          <p className={styles.muted}>After the inputs are supplied, choose Run screening to check again.</p>
        </section>
      )}

      {assessment && (
        <>
          <nav className={styles.tabs} aria-label="Screening sections">
            {tabs.map((candidate) => (
              <button key={candidate.id} type="button" aria-current={candidate.id === tab ? "step" : undefined} onClick={() => setTab(candidate.id)}>
                {candidate.label}
              </button>
            ))}
          </nav>
          <div className={styles.report} aria-label={`${activeTab.label} findings`}>
            {activeTab.id === "Summary" && assessment.officerRecommendationSummary && <p>{assessment.officerRecommendationSummary}</p>}
            {activeTab.id === "Summary" && (assessment.requiredConditions?.length ?? 0) > 0 && (
              <div><h4>Required conditions</h4><ul>{assessment.requiredConditions.map((condition, index) => <li key={index}>{condition}</li>)}</ul></div>
            )}
            {findings.length === 0
              ? <p className={styles.muted}>No findings were recorded for this section.</p>
              : <ul className={styles.findings}>
                  {findings.map((finding, index) => (
                    <li key={`${finding.itemName}-${index}`}>
                      <div className={styles.findingHeading}>
                        <strong>{finding.itemName}</strong>
                        <StatusBadge tone={notAssessedByItem.has(finding.itemName) ? "warning" : finding.isBlocking ? "danger" : finding.requiresHumanReview ? "warning" : "neutral"}>
                          {notAssessedByItem.has(finding.itemName) ? "Not assessed" : finding.isBlocking ? "Blocking" : finding.status === "InsufficientInformation" ? "Missing information" : finding.requiresHumanReview ? "Needs review" : finding.status}
                        </StatusBadge>
                      </div>
                      <p>{notAssessedByItem.get(finding.itemName) ?? finding.details}</p>
                      {(finding.sourceAuthorityOrRule || finding.evidenceReference) && (
                        <small>{[finding.sourceAuthorityOrRule, finding.evidenceReference].filter(Boolean).join(" · ")}</small>
                      )}
                    </li>
                  ))}
                </ul>}
          </div>
          {!state?.isCurrent && <p className={styles.notice}>This is an earlier result and is shown for reference only.</p>}
        </>
      )}

      <footer className={styles.actions}>
        {view?.canContinue && <Button variant="primary" onClick={onContinue}>Continue to Workflow</Button>}
        {showDemoContinue && !view?.canContinue && (
          <div className={styles.demoOnly}>
            <Button variant="secondary" onClick={onDemoContinue}>Continue without screening (demo only)</Button>
            <small>Local demonstration only. It opens the next step on this page and records nothing. The server's own checks are unchanged.</small>
          </div>
        )}
      </footer>
    </section>
  );
}

function labelForKind(kind: string): string {
  switch (kind) {
    case "blockedMissing": return "Blocked";
    case "notRun": return "Not run";
    case "pending": return "Pending";
    case "stale": return "Out of date";
    case "cleared": return "Cleared";
    case "advisory": return "Needs review";
    case "blockedFindings": return "Blocked";
    case "insufficient": return "More information needed";
    default: return "Unknown";
  }
}
