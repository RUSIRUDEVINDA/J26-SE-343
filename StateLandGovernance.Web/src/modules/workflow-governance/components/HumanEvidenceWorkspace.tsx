"use client";

import { useCallback, useEffect, useState } from "react";
import { apiGet, apiPost } from "@/lib/apiClient";
import { ProposalEvidenceViewer } from "./ProposalEvidenceViewer";
import { Button } from "@/shared/components/Button";
import { workflowDevelopmentHeaders, workflowAuthRole } from "../services/workflowDevelopmentHeaders";
import styles from "./HumanEvidenceWorkspace.module.css";

type Source = {
  documentVersionId: string;
  analysisRevision: number;
  runId: string;
  runState: string;
  latestSnapshot?: {
    id: string;
    entries: { factCode: string; sourceKind: string; humanEvidence?: { pageNumber: number; quote: string } }[];
  };
};
type State = { source: Source; canPublish: boolean; authorityRequired: string };

export function HumanEvidenceWorkspace({ caseId, documentId, caseRevision, linkedSnapshotId, fields, onLinked }: {
  caseId: string;
  documentId: string;
  caseRevision: number;
  linkedSnapshotId?: string;
  fields: { factCode: string; displayName: string; status: string; valueKind?: string }[];
  onLinked: () => void;
}) {
  const base = `/api/workflow-governance/cases/${caseId}/proposal/human-evidence`;
  const [state, setState] = useState<State>();
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [success, setSuccess] = useState("");
  const [transcript, setTranscript] = useState("");
  const [publishConsent, setPublishConsent] = useState(false);
  const [code, setCode] = useState("");
  const [kind, setKind] = useState("Text");
  const [value, setValue] = useState("");
  const [page, setPage] = useState("");
  const [quote, setQuote] = useState("");
  const [reason, setReason] = useState("");

  const refresh = useCallback(async () => {
    try {
      setState(await apiGet<State>(`${base}?documentId=${documentId}`,
        workflowDevelopmentHeaders("officer"), workflowAuthRole("officer")));
    } catch {
      setError("Human source review is unavailable. Check your case access and try again.");
    }
  }, [base, documentId]);

  useEffect(() => { void refresh(); }, [refresh]);

  async function act(action: "publish" | "link") {
    const snapshot = state?.source.latestSnapshot;
    if (!snapshot) return;
    setBusy(true);
    setError("");
    setSuccess("");
    try {
      if (action === "publish") {
        await apiPost(`${base}/snapshot`, {
          documentId,
          documentVersionId: state.source.documentVersionId,
          analysisRunId: state.source.runId,
          baseSnapshotId: snapshot.id,
          expectedAnalysisRevision: state.source.analysisRevision,
          observations: [{
            factCode: code,
            valueKind: kind,
            canonicalValue: value,
            pageNumber: Number(page),
            quote,
            reviewReason: reason,
          }],
        }, workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
        setSuccess("Source-backed review saved as a new fact snapshot. Link it explicitly to apply it to this case.");
      } else {
        await apiPost(`${base}/snapshots/${snapshot.id}/link`, {
          documentId,
          documentVersionId: state.source.documentVersionId,
          expectedAnalysisRevision: state.source.analysisRevision,
          expectedCaseRevision: caseRevision,
        }, workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
        onLinked();
        setSuccess("The source-backed fact snapshot is now linked to this case. Screening and workflow review must use this current evidence.");
      }
    } catch {
      setError("The source-backed review could not be saved. Refresh the case and try again.");
    } finally {
      await refresh();
      setBusy(false);
    }
  }

  if (!state) return error ? <p className={styles.error} role="alert">{error}</p> : null;
  const snapshot = state.source.latestSnapshot;
  const candidates = fields.filter(field => !snapshot?.entries.some(entry => entry.factCode === field.factCode));
  const pendingHumanSnapshot = Boolean(snapshot && snapshot.id !== linkedSnapshotId && snapshot.entries.some(entry => entry.sourceKind === "HumanDocumentEvidence"));

  return (
    <section className={styles.workspace} aria-labelledby="human-evidence-title">
      <header className={styles.header}>
        <div>
          <p className={styles.kicker}>Source-backed fact review</p>
          <h3 id="human-evidence-title">Human evidence review</h3>
          <p>Use the proposal PDF to record a value only when its exact page and quoted text support it. This creates a separate review record; it does not alter the original analysis.</p>
        </div>
        <span className={`${styles.runState} ${state.source.runState === "Completed" ? styles.runReady : ""}`}>
          {state.source.runState === "Completed" ? "Source ready" : "Source unavailable"}
        </span>
      </header>

      {!state.canPublish ? (
        <div className={styles.prerequisite}>
          <strong>Reviewer access is required</strong>
          <p>Your current case access can view the source but cannot publish a human evidence review.</p>
        </div>
      ) : !snapshot ? (
        <div className={styles.prerequisite}>
          <strong>Publish the initial fact review first</strong>
          <p>After the first review is published, you can add a PDF page, exact quote, and verified value here. Unmatched candidates are not treated as confirmed facts.</p>
        </div>
      ) : pendingHumanSnapshot ? (
        <div className={styles.prerequisite}>
          <strong>Source-backed review is ready to link</strong>
          <p>Linking this review will make it the current source for downstream case review.</p>
          <Button variant="primary" disabled={busy} onClick={() => void act("link")}>{busy ? "Linking..." : "Link reviewed facts to case"}</Button>
        </div>
      ) : (
        <div className={styles.editor}>
          <div className={styles.fields}>
            <label>Fact to record
              <select value={code} onChange={event => {
                setCode(event.target.value);
                // Start from the value type the extractor uses for this fact; the officer can still change it.
                setKind(candidates.find(field => field.factCode === event.target.value)?.valueKind ?? "Text");
              }}>
                <option value="">Choose a fact</option>
                {candidates.map(field => <option key={field.factCode} value={field.factCode}>{field.displayName} · {field.status}</option>)}
              </select>
            </label>
            <label>Value type
              <select value={kind} onChange={event => setKind(event.target.value)}>
                {["Text", "Identifier", "Integer", "Decimal", "Date", "Boolean"].map(option => <option key={option}>{option}</option>)}
              </select>
            </label>
            <label className={styles.wide}>Verified value
              <input value={value} onChange={event => setValue(event.target.value)} placeholder="Enter the value supported by the PDF" />
            </label>
            <label>PDF page
              <input type="number" min="1" value={page} onChange={event => setPage(event.target.value)} />
            </label>
            <Button variant="secondary" disabled={busy || Number(page) < 1} onClick={async () => {
              setError("");
              try {
                const source = await apiGet<{ text?: string }>(`${base}/page?documentId=${documentId}&pageNumber=${Number(page)}`,
                  workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
                setTranscript(source.text || "");
                if (!source.text) setError("No readable text is available for that PDF page. Check the page in the PDF preview and enter its exact quote.");
              } catch {
                setError("We couldn’t load text for that page. You can still quote the PDF preview directly.");
              }
            }}>Load page text</Button>
            {transcript && <label className={styles.wide}>Text read from selected page<textarea readOnly value={transcript} /></label>}
            <label className={styles.wide}>Exact quote from the PDF<textarea value={quote} onChange={event => setQuote(event.target.value)} placeholder="Copy the words that support the verified value" /></label>
            <label className={styles.wide}>Review explanation<textarea value={reason} onChange={event => setReason(event.target.value)} placeholder="Explain how the quote supports the value" /></label>
          </div>
          <ProposalEvidenceViewer caseId={caseId} documentId={documentId} versionId={state.source.documentVersionId} pageNumber={Number(page) || undefined} />
          <label className={styles.consent}><input type="checkbox" checked={publishConsent} onChange={event => setPublishConsent(event.target.checked)} /> I reviewed this value against the exact PDF page and quote.</label>
          <Button variant="primary" disabled={!publishConsent || busy || state.source.runState !== "Completed" || !snapshot || !code || !value.trim() || Number(page) < 1 || !quote.trim() || !reason.trim()} onClick={() => void act("publish")}>
            {busy ? "Publishing..." : "Save source-backed fact review"}
          </Button>
        </div>
      )}

      {error && <p className={styles.error} role="alert">{error}</p>}
      {success && <p className={styles.success} role="status">{success}</p>}
    </section>
  );
}
