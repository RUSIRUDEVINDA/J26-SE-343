"use client";

import { useEffect, useMemo, useState } from "react";
import { apiGet, apiPost } from "@/lib/apiClient";
import { Button } from "@/shared/components/Button";
import { createProposalCorrectionBatch } from "../services/workflowGovernanceApi";
import { workflowAuthRole, workflowDevelopmentHeaders } from "../services/workflowDevelopmentHeaders";
import { suggestedApplicantInstruction } from "../services/correctionUx";
import { ProposalEvidenceViewer } from "./ProposalEvidenceViewer";
import type { CaseGovernedFieldRowDto } from "../types/caseManagement";
import { projectEffectiveProposalReview, matchesEffectiveProposalFilter, type ProposalObservation } from "../services/effectiveProposalReview";
import styles from "./TemplateCompletenessReview.module.css";

type Observation = ProposalObservation;
type Requirement = { id: string; displayName: string; applicabilityContext?: string };
type Payload = { sourceBinding: { proposalDocumentId?: string; documentVersionId?: string }; template: { requirements: Requirement[] }; observations?: Observation[] };
const states = ["Present", "Missing", "Uncertain", "Unreadable", "Unsupported"];
const emptyPayload: Payload = { sourceBinding: {}, template: { requirements: [] } };

export function TemplateCompletenessReview({ caseId, assessmentId, onChanged, documentId, versionId, corrections = [], noCandidateFacts = [], className = "" }: { caseId: string; assessmentId?: string; onChanged?: () => void | Promise<void>; documentId?: string; versionId?: string; corrections?: { status: string; requiredAction: string; requiredSectionId?: string | null }[]; noCandidateFacts?: CaseGovernedFieldRowDto[]; className?: string }) {
  const base = `/api/workflow-governance/cases/${caseId}`;
  const draftKey = `c3.proposal-review-draft.${caseId}.${versionId || "current"}`;
  const [payload, setPayload] = useState<Payload>(emptyPayload);
  const [rows, setRows] = useState<Observation[]>([]);
  const [filter, setFilter] = useState<"All" | "Needs review" | "Missing" | "Reviewed">("All");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [staged, setStaged] = useState<Set<string>>(new Set());
  const [draftLoaded, setDraftLoaded] = useState(false);
  const [reason, setReason] = useState("");
  const [due, setDue] = useState("");
  const [showPackage, setShowPackage] = useState(false);
  const [instructions, setInstructions] = useState<Record<string, string>>({});
  const [overallMessage, setOverallMessage] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");

  useEffect(() => {
    let cancelled = false;
    queueMicrotask(() => { if (!cancelled) { setPayload(emptyPayload); setRows([]); setStaged(new Set()); setDue(""); setDraftLoaded(false); setSelectedId(null); setShowPackage(false); setError(""); } });
    if (!assessmentId) return () => { cancelled = true; };
    void apiGet<Payload>(`${base}/completeness/proposal/${assessmentId}/observations`, workflowDevelopmentHeaders("officer"), workflowAuthRole("officer")).then((data) => {
      if (cancelled) return;
      setPayload(data);
      setRows(data.template.requirements.map((requirement) => data.observations?.find((item) => item.requirementId === requirement.id) || { requirementId: requirement.id, state: "Uncertain", explanation: "" }));
      try {
        const saved = JSON.parse(localStorage.getItem(draftKey) || "null") as { staged?: string[]; due?: string; instructions?: Record<string, string>; overallMessage?: string } | null;
        const allowed = new Set(data.template.requirements.map((item) => item.id));
        setStaged(new Set((saved?.staged || []).filter((id) => allowed.has(id)))); setDue(saved?.due || ""); setInstructions(saved?.instructions || {}); setOverallMessage(saved?.overallMessage || "");
      } catch { localStorage.removeItem(draftKey); }
      setDraftLoaded(true);
    }).catch((err) => { if (!cancelled) { setError(err instanceof Error ? err.message : "Template review is unavailable."); setDraftLoaded(true); } });
    return () => { cancelled = true; };
  }, [assessmentId, base, draftKey]);

  useEffect(() => { if (draftLoaded) localStorage.setItem(draftKey, JSON.stringify({ staged: [...staged], due, instructions, overallMessage })); }, [draftKey, draftLoaded, due, instructions, overallMessage, staged]);
  const effectiveReview = useMemo(() => projectEffectiveProposalReview(payload.template.requirements, rows, corrections), [corrections, payload.template.requirements, rows]);
  const byId = useMemo(() => new Map(rows.map((row) => [row.requirementId, row])), [rows]);
  const effectiveById = useMemo(() => new Map(effectiveReview.rows.map(row => [row.requirementId, row])), [effectiveReview.rows]);
  const visible = useMemo(() => payload.template.requirements.filter(requirement => matchesEffectiveProposalFilter(effectiveById.get(requirement.id)?.effectiveState ?? "Uncertain", filter)), [effectiveById, filter, payload]);
  const selectedRequirement = payload.template.requirements.find((item) => item.id === selectedId);
  const selected = selectedId ? byId.get(selectedId) : undefined;
  const missing = selected?.state === "Missing";
  const unreviewedCount = effectiveReview.counts.needsReview;
  const packageItems = payload.template.requirements.filter((item) => staged.has(item.id));

  function update(changes: Partial<Observation>) { if (selectedId) setRows((current) => current.map((row) => row.requirementId === selectedId ? { ...row, ...changes } : row)); }
  function stageCurrent() { if (!selectedId || !selected?.explanation?.trim()) return; setStaged((current) => new Set(current).add(selectedId)); setInstructions((current) => ({ ...current, [selectedId]: current[selectedId] || suggestedApplicantInstruction(selectedRequirement?.displayName || selectedId) })); setSelectedId(null); }
  async function persistReview() { if (!assessmentId) return; const detail = await apiGet<{ revision: number }>(base, workflowDevelopmentHeaders("officer"), workflowAuthRole("officer")); await apiPost(`${base}/completeness/proposal/${assessmentId}/correct`, { expectedCaseRevision: detail.revision, reason: "Officer saved proposal review progress.", evidenceReference: "Officer proposal review worklist.", observations: rows }, workflowDevelopmentHeaders("officer"), workflowAuthRole("officer")); }
  async function saveReview() { if (!assessmentId || !selected || !(missing ? selected.explanation?.trim() : reason.trim())) return; setBusy(true); setError(""); try { await persistReview(); setSuccess("Finding saved. Continue reviewing; nothing was sent to the applicant."); setSelectedId(null); await onChanged?.(); } catch (err) { setError(err instanceof Error ? err.message : "Unable to save review progress."); } finally { setBusy(false); } }
  function openPackage() { const defaults = Object.fromEntries(packageItems.map((item) => [item.id, instructions[item.id] || suggestedApplicantInstruction(item.displayName)])); setInstructions((current) => ({ ...defaults, ...current })); setShowPackage(true); }
  async function sendPackage() {
    if (!due || !packageItems.length || packageItems.some((item) => !instructions[item.id]?.trim())) return;
    setBusy(true); setError("");
    try {
      await persistReview();
      await createProposalCorrectionBatch(caseId, packageItems.map((item) => { const observation = byId.get(item.id); const instruction = instructions[item.id].trim(); return { requiredSectionId: item.id, friendlyItemName: item.displayName, issue: observation?.explanation?.trim() || "Required information is missing or needs correction.", originalValue: observation?.textSpan || null, officerInstructions: overallMessage.trim() ? `${instruction}\n\nAdditional message: ${overallMessage.trim()}` : instruction }; }), new Date(due).toISOString());
      setSuccess(`${packageItems.length} correction request(s) were sent together.`); setShowPackage(false); setDraftLoaded(false); localStorage.removeItem(draftKey); setStaged(new Set()); setDue(""); setInstructions({}); setOverallMessage(""); await onChanged?.(); window.dispatchEvent(new CustomEvent("open-case-view", { detail: "corrections" }));
    } catch (err) { setError(err instanceof Error ? err.message : "Unable to send the correction package."); } finally { setBusy(false); }
  }

  return <section className={`${styles.review} ${className}`} aria-label="Proposal completeness review">
    <div className={styles.heading}><div><h3>Proposal Review Checklist</h3><p>Review every requirement before sending a correction package.</p></div><div className={styles.counts}><span>{effectiveReview.counts.total} Total</span><strong>{effectiveReview.counts.satisfied} Satisfied</strong><em>{effectiveReview.counts.resolved} Resolved</em><i>{effectiveReview.counts.missing} Missing</i><b>{effectiveReview.counts.needsReview} Needs Review</b></div></div>
    {error && <p className={styles.error} role="alert">{error}</p>}{success && <p className={styles.success} role="status">{success}</p>}{!assessmentId && <p>Assess the proposal first.</p>}
    {payload && <><div className={styles.filterLabel}>Filter requirements</div><div className={styles.filters} role="group" aria-label="Filter requirements">{(["All", "Needs review", "Missing", "Reviewed"] as const).map((option) => <button key={option} type="button" aria-pressed={filter === option} onClick={() => setFilter(option)}>{option}</button>)}</div><div className={styles.tableWrap}><table className={styles.worklist}><colgroup><col className={styles.requirementColumn}/><col className={styles.findingColumn}/><col className={styles.packageColumn}/><col className={styles.actionColumn}/></colgroup><thead><tr><th>Requirement</th><th>Finding</th><th>Correction / Status</th><th /></tr></thead><tbody>{visible.map((requirement) => { const row = byId.get(requirement.id)!; const current = effectiveById.get(requirement.id)!; return <tr key={requirement.id}><td><strong>{requirement.displayName}</strong>{requirement.applicabilityContext && <small>{requirement.applicabilityContext}</small>}</td><td><span className={`${styles.status} ${styles[`status${current.effectiveState}`] || ""}`}>{current.effectiveState}</span>{current.resolvedFrom && <small>Original assessment: {current.resolvedFrom}. Applicant correction accepted.</small>}{row.explanation && current.effectiveState !== "Resolved" && <small>{row.explanation}</small>}</td><td>{staged.has(requirement.id) ? <span className={styles.staged}>Included</span> : current.effectiveState === "Resolved" ? "Accepted" : "—"}</td><td><Button variant="secondary" onClick={() => current.effectiveState === "Resolved" ? window.dispatchEvent(new CustomEvent("open-case-view", { detail: "corrections" })) : setSelectedId(requirement.id)}>{current.effectiveState === "Resolved" ? "View correction" : "Review"}</Button></td></tr>; })}{(filter === "All" || filter === "Needs review" || filter === "Missing") && noCandidateFacts.map((fact) => <tr key={`no-candidate-${fact.factCode}`}><td><strong>{fact.displayName}</strong><small>Proposal fact</small></td><td><span className={`${styles.status} ${styles.statusMissing}`}>No candidate</span><small>No value was extracted. Check the proposal PDF and request clarification if needed.</small></td><td>Needs review</td><td><Button variant="secondary" onClick={() => window.dispatchEvent(new CustomEvent("open-case-view", { detail: { view: "facts", factCode: fact.factCode } }))}>Open PDF</Button></td></tr>)}</tbody></table></div><section className={styles.batch}><div><h4>Applicant correction package</h4><p>{staged.size ? `${staged.size} selected correction(s) are ready to send.${unreviewedCount > 0 ? ` ${unreviewedCount} other item(s) still need review.` : ""}` : unreviewedCount > 0 ? `Review items and add corrections to the package. ${unreviewedCount} item(s) need review.` : "Add required corrections from reviewed items."}</p></div><Button variant="primary" disabled={busy || !staged.size} onClick={openPackage}>Send correction package</Button></section></>}
    {selectedRequirement && selected && <div className={styles.overlay} role="presentation" onMouseDown={() => !busy && setSelectedId(null)}><section className={styles.modal} role="dialog" aria-modal="true" aria-labelledby="review-title" onMouseDown={(event) => event.stopPropagation()}><header><div><p className={styles.modalKicker}>Review requirement</p><h3 id="review-title">{selectedRequirement.displayName}</h3></div><button type="button" className={styles.close} onClick={() => setSelectedId(null)} aria-label="Close review">×</button></header><div className={styles.modalGrid}><div className={styles.form}><p><strong>Extracted answer:</strong> {selected.textSpan || "No grounded answer found. Review the proposal before deciding."}</p><label>Finding<select value={selected.state} onChange={(event) => update({ state: event.target.value })}>{states.map((state) => <option key={state}>{state}</option>)}</select></label>{!missing && <><label>Source page<input type="number" min={1} value={selected.pageNumber ?? ""} onChange={(event) => update({ pageNumber: event.target.value ? Number(event.target.value) : null })} /></label><label>Exact evidence quote<textarea value={selected.textSpan ?? ""} onChange={(event) => update({ textSpan: event.target.value || null })} /></label></>}{missing && <p className={styles.missingGuidance}>Missing means this information was not found. No page number is required.</p>}<label>{missing ? "What must the applicant provide?" : "Finding explanation"}<textarea value={selected.explanation ?? ""} onChange={(event) => update({ explanation: event.target.value })} /></label>{!missing && <><label>Officer review reason<textarea value={reason} onChange={(event) => setReason(event.target.value)} /></label></>}<div className={styles.modalActions}><Button variant="secondary" onClick={() => setSelectedId(null)}>Close</Button><Button disabled={busy || !(missing ? selected.explanation?.trim() : reason.trim())} onClick={() => void saveReview()}>Save finding</Button>{selected.state !== "Present" && <Button variant="primary" disabled={busy || !selected.explanation?.trim() || staged.has(selected.requirementId)} onClick={stageCurrent}>{staged.has(selected.requirementId) ? "Already included" : "Add to correction package"}</Button>}</div></div><ProposalEvidenceViewer caseId={caseId} documentId={payload.sourceBinding.proposalDocumentId || documentId} versionId={payload.sourceBinding.documentVersionId || versionId} pageNumber={selected.pageNumber} /></div></section></div>}
    {showPackage && <div className={styles.overlay} role="presentation" onMouseDown={() => !busy && setShowPackage(false)}><section className={`${styles.modal} ${styles.packageModal}`} role="dialog" aria-modal="true" aria-labelledby="package-title" onMouseDown={(event) => event.stopPropagation()}><header><div><p className={styles.modalKicker}>Correction package</p><h3 id="package-title">Request applicant corrections</h3><p>Review the missing information below and add any instructions before sending the request.</p></div><button type="button" className={styles.close} onClick={() => setShowPackage(false)} aria-label="Close correction package">×</button></header><div className={styles.packageBody}>{packageItems.map((item, index) => { const row = byId.get(item.id); return <article className={styles.packageItem} key={item.id}><h4>{index + 1}. {item.displayName}</h4><p><strong>Status:</strong> {row?.state === "Missing" ? "Missing information" : "Needs additional information"}</p><p className={styles.internalFinding}><strong>Current finding:</strong> {row?.explanation || "The proposal does not provide enough information."}</p><label>Instruction to applicant<textarea value={instructions[item.id] || ""} onChange={(event) => setInstructions((current) => ({ ...current, [item.id]: event.target.value }))} /></label></article>; })}<label className={styles.overallMessage}>Additional message to applicant (optional)<textarea value={overallMessage} onChange={(event) => setOverallMessage(event.target.value)} placeholder="Add any overall guidance for the applicant." /></label><label className={styles.dueDate}>Due date<input type="datetime-local" value={due} onChange={(event) => setDue(event.target.value)} /></label><div className={styles.packageActions}><Button variant="secondary" onClick={() => setShowPackage(false)}>Cancel</Button><Button variant="primary" disabled={busy || !due || packageItems.some((item) => !instructions[item.id]?.trim())} onClick={() => void sendPackage()}>{busy ? "Sending..." : "Send correction request"}</Button></div></div></section></div>}
  </section>;
}
