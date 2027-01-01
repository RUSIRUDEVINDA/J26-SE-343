"use client";

import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { apiGet, apiPost, apiDownload } from "@/lib/apiClient";
import s from "./FinancialFlow.module.css";
import { MAX_PROPOSAL_JSON_BYTES, parseProposalImport } from "../utils/proposalImport";
import type { ProposalConsistencyReview, ReviewedProposalFinancials } from "../types/proposalReview";

type Reference = { id: string; document: string; role: string; pdfPage: number; pdfPages: number[]; summary: string };
export type ProposalDraft = { proposalId: string; generationMode: string; templateVersion: string; text: string; warnings: string[]; consistencyReview?: ProposalConsistencyReview;
  sections: { number: number; title: string; content: string; missingFields: string[]; references: Reference[]; suggestedNarrative: string | null }[] };
export type ProposalInput = { applicationId: string; projectName: string; facts: Record<string, string>; budget: Record<string, string>; useAi: boolean; language: string };
export const initialProposalInput: ProposalInput = { applicationId: "", projectName: "", facts: {}, budget: {}, useAi: false, language: "en" };
type Requirements = { aiConfigured: boolean; templateVersion: string; sections: { number: number; title: string; sinhalaTitle: string; fields: { key: string; label: string }[] }[] };

export function ProposalWorkbench({ reviewedFinancials, purpose, setPurpose, input, setInput, proposal, onGenerated, onInvalidate }: {
  reviewedFinancials: ReviewedProposalFinancials | null; purpose: string; setPurpose: (value: string) => void; input: ProposalInput; setInput: (value: ProposalInput) => void;
  proposal: ProposalDraft | null; onGenerated: (value: ProposalDraft) => void; onInvalidate: () => void;
}) {
  const [requirements, setRequirements] = useState<Requirements | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [importing, setImporting] = useState(false);
  const [importNotice, setImportNotice] = useState("");
  const [reviewResult, setReviewResult] = useState<{ requestJson: string; review: ProposalConsistencyReview | null; error: string } | null>(null);
  const generation = useRef<AbortController | null>(null);
  const budget = Object.fromEntries(Object.entries(input.budget).map(([key, value]) => [key, value.trim() ? Number(value) : null]));
  const requestJson = JSON.stringify({ ...input, budget, purpose, reviewedFinancials });
  const latestRequest = useRef(requestJson);
  const canReview = Boolean(input.applicationId.trim() && input.projectName.trim() && purpose.trim());
  const review = reviewResult?.requestJson === requestJson ? reviewResult.review : null;
  const reviewError = reviewResult?.requestJson === requestJson ? reviewResult.error : "";
  const checking = canReview && reviewResult?.requestJson !== requestJson;
  useEffect(() => () => { generation.current?.abort(); }, []);
  useEffect(() => {
    latestRequest.current = requestJson;
    if (!canReview) return;
    const controller = new AbortController();
    let active = true;
    const timer = setTimeout(() => {
      apiPost<ProposalConsistencyReview>("/api/lease-feasibility/proposals/review", JSON.parse(requestJson), { signal: controller.signal })
        .then(value => { if (active) setReviewResult({ requestJson, review: value, error: "" }); })
        .catch(error => { if (active) setReviewResult({ requestJson, review: null, error: error instanceof Error ? error.message : "Financial comparison failed." }); });
    }, 400);
    return () => { active = false; clearTimeout(timer); controller.abort(); generation.current?.abort(); };
  }, [requestJson, canReview]);
  useEffect(() => {
    let active = true;
    apiGet<Requirements>("/api/lease-feasibility/proposals/requirements").then(value => { if (active) setRequirements(value); })
      .catch(error => { if (active) setError(error instanceof Error ? error.message : "Could not load proposal requirements."); });
    return () => { active = false; };
  }, []);
  const update = (next: ProposalInput) => { setInput(next); onInvalidate(); };
  const importFile = async (file: File) => {
    if (!requirements) return;
    setImporting(true); setError(""); setImportNotice("");
    try {
      if (!file.name.toLowerCase().endsWith(".json")) throw new Error("Choose a .json proposal input file.");
      if (file.size > MAX_PROPOSAL_JSON_BYTES) throw new Error("Choose a JSON file smaller than 250 KB.");
      const imported = parseProposalImport(await file.text(), requirements.sections.flatMap(section => section.fields.map(field => field.key)));
      if (reviewedFinancials && imported.input.budget.monthlyLeasePayment === undefined)
        imported.input.budget.monthlyLeasePayment = String(reviewedFinancials.lease);
      setInput(imported.input); setPurpose(imported.purpose); onInvalidate();
      setImportNotice(`Loaded ${file.name}: ${Object.values(imported.input.facts).filter(Boolean).length} Department answers. Previous proposal draft cleared. Review inputs, then generate. AI is off until you select it.${imported.sampleNotice ? ` ${imported.sampleNotice}` : ""}`);
    } catch (error) { setError(error instanceof Error ? error.message : "Could not import proposal JSON."); }
    finally { setImporting(false); }
  };
  const generate = async () => {
    setBusy(true); setError("");
    const controller = new AbortController(); generation.current = controller;
    const submitted = requestJson;
    try {
      const result = await apiPost<ProposalDraft>("/api/lease-feasibility/proposals/generate", JSON.parse(submitted), { signal: controller.signal });
      if (!controller.signal.aborted && latestRequest.current === submitted) onGenerated(result);
    } catch (error) { setError(error instanceof Error ? error.message : "Proposal generation failed."); }
    finally { setBusy(false); }
  };
  return <>
    <section className={s.card}><h2>Project proposal</h2><p>The Word and printable PDF outputs follow the Department form, with tables, writing lines, diagram spaces and the closing signature block.</p><button className={s.button} type="button" onClick={async () => { try { await apiDownload("/api/lease-feasibility/proposals/export/docx", { text: "", blankForm: true }, "land-department-blank-form.docx"); } catch (error) { setError(error instanceof Error ? error.message : "Blank form export failed"); } }}>Download blank Department form</button><p>Complete the Department&apos;s 14 sections. Unknown information remains flagged. Budgets are project estimates; reference examples do not establish approval outcomes.</p>
      <p className={s.muted}>{reviewedFinancials ? "Your user-confirmed financial assessment will be recalculated and included separately from project sales." : "No confirmed financial assessment is included. Complete financial review and assessment to add it."}</p>
      {reviewedFinancials ? <section aria-label="Carried financial evidence"><h3>Financial evidence carried from your review</h3>
        <dl className={s.details}>{[["Reviewed monthly income", reviewedFinancials.income], ["Historical average bank balance", reviewedFinancials.balance], ["Monthly debt repayments", reviewedFinancials.debt], ["Lease payment used in assessment", reviewedFinancials.lease]].map(([label, value]) => <div key={label}><dt>{label}</dt><dd>LKR {Number(value).toLocaleString("en-LK")}</dd></div>)}</dl>
        <p>{reviewedFinancials.includeCrib ? `Original CRIB grade: ${reviewedFinancials.grade}.` : "CRIB not included; credit history was not assessed."} These are user-confirmed inputs; the API recalculates the score. Historical average balance does not establish available investment funds.</p>
        <ul>{reviewedFinancials.documents.map(document => <li key={document.kind}>{document.fileName} · {document.kind} · {document.pagesRead}/{document.totalPages} pages</li>)}</ul>
        <details><summary>Where the financial values came from</summary>{Object.entries(reviewedFinancials.fieldSources).map(([key, source]) => <p key={key}><strong>{key}:</strong> {source}</p>)}</details>
        <Link href="/component-02/extracted-data">Review or correct financial evidence</Link>
      </section> : <p><Link href="/component-02/extracted-data">Review OCR inputs</Link>, confirm them, then <Link href="/component-02/assessment">run the assessment</Link> to carry evidence into this proposal. Drafting without it cannot check personal affordability.</p>}
      <fieldset disabled={busy || importing} style={{ border: 0, padding: 0, minWidth: 0 }}>
        <label className={s.field}>Upload proposal answers (.json, up to 250 KB)
          <input type="file" accept=".json,application/json" disabled={!requirements} onChange={event => { const file = event.target.files?.[0]; event.target.value = ""; if (file) void importFile(file); }} />
        </label>
        <p className={s.muted}>Replaces project answers and budget, and clears the previous draft. Does not import or verify personal financial evidence. Existing confirmed financial review stays separate.</p>
        <p>Fictional examples: <a href="/proposal-samples/vegetable-nursery.json" download>Vegetable nursery</a> · <a href="/proposal-samples/spice-processing.json" download>Spice processing</a> · <a href="/proposal-samples/mushroom-farm.json" download>Mushroom farm</a> · <a href="/proposal-samples/README.md" download>Instructions</a></p>
        <p>Test cases: <a href="/proposal-samples/pass-complete.json" download>Pass: complete inputs</a> · <a href="/proposal-samples/fail-missing-answers.json" download>Fail: missing answers</a> · <a href="/proposal-samples/fail-invalid-budget.json" download>Fail: invalid budget</a> · <a href="/proposal-samples/fail-financial-review.json" download>Fail: loss-making project</a>. These test input validation and review; they do not predict official approval.</p>
        {importNotice && <p role="status" className={s.success}>{importNotice}</p>}
        <div className={s.columns}>
          <label className={s.field}>Application reference<input maxLength={120} value={input.applicationId} onChange={e => update({ ...input, applicationId: e.target.value })} /></label>
          <label className={s.field}>Project name<input maxLength={200} value={input.projectName} onChange={e => update({ ...input, projectName: e.target.value })} /></label>
        </div>
        <label className={s.field}>Proposed lease purpose<textarea maxLength={2000} rows={3} value={purpose} onChange={e => { setPurpose(e.target.value); onInvalidate(); }} /></label>
        <label className={s.field}>Draft language<select value={input.language} onChange={e => update({ ...input, language: e.target.value })}><option value="en">English</option><option value="si">Sinhala headings / Sinhala AI narrative</option></select></label>
        {requirements?.sections.map(section => <details key={section.number} style={{ margin: "16px 0" }}><summary><strong>{section.number}. {input.language === "si" ? section.sinhalaTitle : section.title}</strong> · {section.fields.filter(f => input.facts[f.key]?.trim()).length}/{section.fields.length} fields entered</summary>
          {section.fields.map(field => <label className={s.field} key={field.key} style={{ marginTop: 12 }}>{field.label}<textarea rows={2} maxLength={4000} value={input.facts[field.key] || ""} onChange={e => update({ ...input, facts: { ...input.facts, [field.key]: e.target.value } })} placeholder={["employment", "materials", "materialCosts", "salesPlan", "workingCapital", "investmentPlan", "schedule"].includes(field.key) ? "For table rows, separate columns with | and put each row on a new line. Free text is preserved as notes. Leave unknown cells empty." : "Leave unknown information blank"} /></label>)}
        </details>)}
        <h3>Project financial estimates (LKR)</h3><p>Keep future business sales separate from reviewed personal income. Enter operating costs excluding production costs and the lease below, so the lease is counted once. Annual projections use 12 identical operating months; explain startup delays and seasonality in sections 6 and 11.</p>
        {[["initialInvestment", "Total initial investment"], ["ownFunding", "Planned own funding"], ["monthlySales", "Monthly sales revenue"], ["monthlyProductionCosts", "Monthly production costs"], ["monthlyOperatingCosts", "Monthly operating costs (excluding production and lease)"], ["monthlyLeasePayment", "Proposed monthly lease payment"]].map(([key, label]) =>
          <label key={key} className={s.field}>{label}<input type="number" min="0" max="1000000000000" step="0.01" value={input.budget[key] || ""} placeholder="Unknown" onChange={e => update({ ...input, budget: { ...input.budget, [key]: e.target.value } })} /></label>)}
        {reviewedFinancials && <button className={s.button} type="button" onClick={() => update({ ...input, budget: { ...input.budget, monthlyLeasePayment: String(reviewedFinancials.lease) } })}>Use assessed lease payment (LKR {reviewedFinancials.lease.toLocaleString("en-LK")})</button>}
        {checking && <p role="status">Checking financial consistency…</p>}
        {reviewError && <p role="alert" className={s.error}>Financial consistency check unavailable: {reviewError}</p>}
        {review && <FinancialConsistencyPanel review={review} />}
        <label className={s.checkbox}><input type="checkbox" checked={input.useAi} disabled={!requirements?.aiConfigured} onChange={e => update({ ...input, useAi: e.target.checked })} /> Use AI narrative suggestions. Project statements are sent to the configured model; review all returned suggestions.</label>
        <p className={s.muted}>{requirements?.aiConfigured ? "AI drafting is configured." : "AI drafting is not configured. Source-linked structured drafting is available."} Personal identity fields and original financial documents are excluded from the AI request. Avoid entering personal details in project narrative fields.</p>
        <button type="button" className={s.button} disabled={!requirements || busy || !input.applicationId.trim() || !input.projectName.trim() || !purpose.trim()} onClick={generate}>{busy ? "Preparing proposal…" : input.useAi ? "Generate with retrieved references" : "Generate structured draft"}</button>
      </fieldset>
      {error && <p role="alert" className={s.error}>{error}</p>}
      {proposal && <div className={s.success} role="status"><span>14-section draft prepared · {proposal.sections.reduce((n, section) => n + section.missingFields.length, 0)} missing items.</span><Link className={s.button} href="/component-02/proposal-editor">Review draft</Link></div>}
    </section>
    {proposal && <ProposalEvidence proposal={proposal} showConsistency={false} />}
  </>;
}

export function ProposalEvidence({ proposal, showConsistency = true }: { proposal: ProposalDraft; showConsistency?: boolean }) {
  return <section className={s.card}>{showConsistency && proposal.consistencyReview && <FinancialConsistencyPanel review={proposal.consistencyReview} />}<h2>Requirements and retrieved sources</h2><p>{proposal.generationMode === "retrieval-augmented-ai" ? "Retrieved references supported AI narrative suggestions. Every suggestion needs review." : "Structured draft using reviewed references. No language model was run."}</p>
    {proposal.sections.map(section => <details key={section.number} style={{ marginBottom: 12 }}><summary>{section.number}. {section.title} · {section.missingFields.length} missing</summary>
      {section.missingFields.length > 0 && <p className={s.error}>To complete: {section.missingFields.join("; ")}</p>}
      {section.references.map(reference => <p key={reference.id}><strong>[{reference.id}] {reference.document} · PDF pages {(reference.pdfPages || [reference.pdfPage]).join(", ")}</strong><br />{reference.role === "requirement" ? "Department requirement" : "Example; approval outcome unverified"}<br />{reference.summary}</p>)}
    </details>)}
    {proposal.warnings.map(warning => <p key={warning} className={s.muted}>{warning}</p>)}
  </section>;
}

function FinancialConsistencyPanel({ review }: { review: ProposalConsistencyReview }) {
  return <section aria-label="Financial consistency review"><h3>Financial consistency review</h3>
    <p>{review.status === "conflicts-found" ? "Financial conflicts need attention before relying on this draft." : review.status === "financial-evidence-missing" ? "No confirmed personal financial assessment is linked." : review.status === "review-required" ? "Supporting evidence or clarification is still required." : "No conflicts detected by these checks; this is not approval or evidence verification."}</p>
    {review.snapshot && <p>Recalculated assessment: <strong>{review.snapshot.grade} · {review.snapshot.score}/100 · {review.snapshot.action}</strong>. Available monthly lease capacity: LKR {review.snapshot.availableMonthlyLeasePayment.toLocaleString("en-LK")} under the research 60% rule.</p>}
    <p>Projected monthly surplus after the separately estimated lease: <strong>{review.monthlySurplusAfterLease == null ? "Needs complete budget" : `LKR ${review.monthlySurplusAfterLease.toLocaleString("en-LK")}`}</strong>. Excludes unpriced tax, finance, depreciation and startup effects.</p>
    <ul>{review.findings.map(finding => <li key={finding.code} className={finding.severity === "error" ? s.error : undefined}><strong>{finding.severity === "error" ? "Conflict" : "Review"}:</strong> {finding.message}</li>)}</ul>
    <p className={s.muted}>Checks guide your review. Draft generation remains available; it does not approve an applicant or prove that capital is available.</p>
  </section>;
}
