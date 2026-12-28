"use client";

import { useState, type FormEvent } from "react";
import { Button } from "@/shared/components/Button";
import type { CaseScreeningState } from "../types/caseScreening";
import { acknowledgementReasonProblem, acknowledgementStatus, ACK_REASON_MAX, decisionView, usesNonDefaultApplicability } from "../services/screeningDecisionView";
import styles from "./ScreeningResultPanel.module.css";

export type ScreeningDecisionNoticeProps = {
  state: CaseScreeningState | null;
  /** Present only when the page can save an acknowledgement. */
  onAcknowledge?: (reason: string) => void;
  acknowledging?: boolean;
  acknowledgeError?: string | null;
};

/** The C3 decision after screening, the banner for a demonstration applicability profile, C3's notes, and the extent acknowledgement. */
export function ScreeningDecisionNotice({ state, onAcknowledge, acknowledging, acknowledgeError }: ScreeningDecisionNoticeProps) {
  const [reason, setReason] = useState("");
  const [problem, setProblem] = useState<string | null>(null);
  if (!state) return null;
  const decision = decisionView(state.decision);
  const ack = acknowledgementStatus(state);
  const notes = (state.notes ?? []).filter((n) => n && n.trim());
  const submit = (event: FormEvent) => {
    event.preventDefault();
    const found = acknowledgementReasonProblem(reason);
    if (found) { setProblem(found); return; }
    setProblem(null); onAcknowledge?.(reason.trim());
  };
  return (
    <>
      {usesNonDefaultApplicability(state) && (
        <aside className={styles.demoBanner} role="note" data-applicability-profile={state.applicabilityProfile ?? undefined}>
          <strong>Demo applicability profile in use.</strong> {state.applicabilityLabel ?? "Which rules apply is not yet confirmed."}
        </aside>
      )}
      {decision && (
        <section className={`${styles.result} ${styles[decision.tone]}`} aria-label="Screening decision" data-screening-decision={decision.kind}>
          <div className={styles.resultHeading}><h3>{decision.title}</h3></div>
          <p>{decision.who}</p>
          <p>{decision.reason}</p>
          {decision.missing.length > 0 && (<><strong>Inputs still needed</strong><ul>{decision.missing.map((m) => <li key={m}>{m}</li>)}</ul></>)}
          {decision.notAssessed.length > 0 && (<><strong>Not assessed (no input was available, so these are not counted as satisfied)</strong>
            <ul data-not-assessed>{decision.notAssessed.map((n) => <li key={n}>{n}</li>)}</ul></>)}
          {decision.confirmedOutsideScreening.length > 0 && (<><strong>Confirmed outside this screening (C4 does not assess these and they do not hold the case)</strong>
            <ul>{decision.confirmedOutsideScreening.map((c) => <li key={c}>{c}</li>)}</ul></>)}
          {decision.conditions.length > 0 && (<><strong>Conditions recorded for the Commissioner (notes only, not applied)</strong>
            <ul>{decision.conditions.map((c) => <li key={c}>{c}</li>)}</ul></>)}
        </section>
      )}
      {notes.length > 0 && (
        <section className={styles.notice} aria-label="Screening notes" data-screening-notes="true"><ul>{notes.map((n) => <li key={n}>{n}</li>)}</ul></section>
      )}
      {(ack === "needed" || ack === "stale") && onAcknowledge && (
        <form className={styles.parcelForm} onSubmit={submit} aria-label="Acknowledge the extent difference" data-extent-acknowledgement={ack}>
          <strong>{ack === "stale" ? "The earlier acknowledgement is stale" : "The proposal's extent differs from the confirmed parcel"}</strong>
          <label htmlFor="extent-ack-reason">Why is this difference acceptable? Your name and the time are recorded.</label>
          <textarea id="extent-ack-reason" value={reason} onChange={(event) => setReason(event.target.value)} rows={2} maxLength={ACK_REASON_MAX}
            disabled={acknowledging} aria-invalid={problem ? true : undefined} />
          {problem && <small role="alert" className={styles.parcelError}>{problem}</small>}
          {acknowledgeError && <small role="alert" className={styles.parcelError}>{acknowledgeError}</small>}
          <div className={styles.parcelRow}>
            <Button type="submit" variant="secondary" disabled={acknowledging}>{acknowledging ? "Saving…" : "Acknowledge the difference"}</Button>
          </div>
          <small className={styles.muted}>Only the officer assigned to this case can save this. It stops applying if the verified facts or the parcel change.</small>
        </form>
      )}
      {ack === "acknowledged" && <small className={styles.muted} data-extent-acknowledgement="acknowledged">Extent difference acknowledged (see the note above for who and when).</small>}
    </>
  );
}
