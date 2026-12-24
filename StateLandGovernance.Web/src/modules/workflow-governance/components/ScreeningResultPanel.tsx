"use client";

import { useState } from "react";
import { Button } from "@/shared/components/Button";
import { StatusBadge } from "@/shared/components/StatusBadge";
import type { CaseScreeningState } from "../types/caseScreening";
import { groupMissingInputs } from "../services/screeningMissingInputs";
import { screeningView } from "../services/screeningView";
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
};

const tabs = [
  { id: "Summary", label: "Summary", dimension: null },
  { id: "Regulatory", label: "Regulatory", dimension: "Regulatory" },
  { id: "Conflict", label: "Conflict", dimension: "Conflict" },
  { id: "EarlyGovernance", label: "Early governance", dimension: "EarlyGovernance" },
] as const;

type TabId = (typeof tabs)[number]["id"];

export function ScreeningResultPanel(props: ScreeningResultPanelProps) {
  const { state, loading, running, error, notice, onRun, onContinue, showDemoContinue, onDemoContinue } = props;
  const [tab, setTab] = useState<TabId>("Summary");
  const view = screeningView(state);
  const groups = groupMissingInputs(state?.missingInputs);
  const assessment = state?.latestAssessment?.assessment;
  const activeTab = tabs.find((candidate) => candidate.id === tab) ?? tabs[0];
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
      {error && <p role="alert" className={styles.error}>{error}</p>}
      {notice && <p role="status" className={styles.notice}>{notice}</p>}
      {state && !state.verifiedFactSnapshotId && <p className={styles.notice}>There is no verified fact snapshot yet, so screening cannot run. Finish fact verification first.</p>}

      {state?.isDevelopmentSpatialMock && (
        <aside className={styles.demoBanner}>
          <strong>Demonstration spatial input.</strong> {state.spatialProvenanceLabel ?? "This case uses development parcel data, not a real C1 parcel."}
        </aside>
      )}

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
                        <StatusBadge tone={finding.isBlocking ? "danger" : finding.requiresHumanReview ? "warning" : "neutral"}>
                          {finding.isBlocking ? "Blocking" : finding.status === "InsufficientInformation" ? "Missing information" : finding.requiresHumanReview ? "Needs review" : finding.status}
                        </StatusBadge>
                      </div>
                      <p>{finding.details}</p>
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
