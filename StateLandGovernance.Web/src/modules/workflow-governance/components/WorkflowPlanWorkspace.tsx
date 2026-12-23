"use client";

import { useEffect, useState } from "react";
import { ApiClientError, apiGet, apiPost } from "@/lib/apiClient";
import { workflowAuthRole, workflowDevelopmentHeaders } from "../services/workflowDevelopmentHeaders";
import { Button } from "@/shared/components/Button";
import { SuggestedInstitutions } from "./SuggestedInstitutions";
import { addInstitutionBody, addInstitutionPath, additionLabel, canSubmitAddition, institutionLabel, planAdditionReason,
  type PlanAdditionAvailability, type PlanSuggestion } from "../services/suggestedInstitutions";
import styles from "./WorkflowPlanWorkspace.module.css";

type Plan = { id: string; revision: number; status: string; snapshotId: string; ruleIdentifier: string; ruleVersion: string;
  binding: string; generatedBy: string; approvedBy?: string; createdAt: string; approvedAt?: string; revisionReason?: string;
  requiredEvidence: string[]; stages: { id: string; code: string; institution: string; capability: string; type: string;
    dependencies: string[]; targetDays?: number; explanation: string }[] };
type State = { caseId: string; caseRevision: number; snapshotId?: string; ready: boolean; missingInputs: string[];
  binding?: string; activePlan?: Plan; history: Plan[]; canApprove: boolean; suggestions?: PlanSuggestion[];
  addableInstitutions?: string[]; addition?: PlanAdditionAvailability };
const path = (id: string) => `/api/workflow-governance/cases/${encodeURIComponent(id)}/workflow-plan`;
const institutionNames: Record<string,string> = {
  DS: "Divisional Secretariat", DEPARTMENT_OF_AGRICULTURE: "Department of Agriculture",
  IRRIGATION_DEPARTMENT: "Irrigation Department", SURVEY_DEPARTMENT: "Survey Department",
  PROVINCIAL_LC: "Provincial Land Commissioner's Department", INTER_PROVINCIAL_LC: "Inter-Provincial Land Commissioner's Department",
  VALUATION_DEPARTMENT: "Valuation Department", LCGD: "Land Commissioner General's Department",
  MINISTRY_OF_LANDS: "Ministry of Lands", MINISTER_OF_LANDS: "Minister of Lands",
  CENTRAL_ENVIRONMENTAL_AUTHORITY: "Central Environmental Authority", COAST_CONSERVATION_DEPARTMENT: "Coast Conservation Department",
  TOURISM_DEVELOPMENT_AUTHORITY: "Sri Lanka Tourism Development Authority", FOREST_DEPARTMENT: "Department of Forest Conservation",
  WILDLIFE_CONSERVATION_DEPARTMENT: "Department of Wildlife Conservation", URBAN_DEVELOPMENT_AUTHORITY: "Urban Development Authority",
  LOCAL_AUTHORITY: "Local Authority", DEPARTMENT_OF_ARCHAEOLOGY: "Department of Archaeology"
};
const displayInstitution = (code:string) => institutionNames[code] || code.split("_").map(x=>x.charAt(0)+x.slice(1).toLowerCase()).join(" ");
function dsName(plan?: Plan) {
  const explanation=plan?.stages.map(s=>s.explanation).find(x=>x.includes("DS area="));
  const match=explanation?.match(/DS area=([^;]+)/i);
  return match?.[1]?.trim();
}
function simpleEvidence(stage:Plan["stages"][number], resolvedDs?:string) {
  if(stage.institution==="DS") return `The verified proposal location is inside ${resolvedDs || "this"} Divisional Secretariat area.`;
  if(stage.institution==="DEPARTMENT_OF_AGRICULTURE") return "The verified proposal is for agricultural land use.";
  if(stage.institution==="IRRIGATION_DEPARTMENT") return "The local-area dataset identifies irrigation and water-supply needs for this location.";
  if(stage.institution==="SURVEY_DEPARTMENT") return "A land survey is required after the DS and applicable agency reviews.";
  if(stage.institution==="PROVINCIAL_LC") return "The land is within one province, so the provincial route applies.";
  if(stage.institution==="INTER_PROVINCIAL_LC") return "The land crosses provincial responsibility, so the inter-provincial route applies.";
  if(stage.institution==="VALUATION_DEPARTMENT") return "The land must be valued after the land commissioner review.";
  if(stage.institution==="LCGD") return "The mandatory approval sequence requires Land Commissioner General review after valuation.";
  if(stage.institution==="MINISTRY_OF_LANDS") return "The mandatory approval sequence requires Ministry review after LCGD.";
  if(stage.institution==="MINISTER_OF_LANDS") return "The mandatory approval sequence assigns the final decision to the Minister of Lands.";
  const firstSentence=stage.explanation.split(/(?<=[.!?])\s/)[0];
  return firstSentence || "This institution is required by the matched routing rule.";
}
export function WorkflowPlanWorkspace({ caseId }: { caseId: string }) {
  const [state, setState] = useState<State | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [refreshing, setRefreshing] = useState(false);
  const [refreshNotice, setRefreshNotice] = useState("");
  const [reason, setReason] = useState("");
  const [pick, setPick] = useState("");
  const [pickReason, setPickReason] = useState("");
  async function refresh(showConfirmation = false) {
    setRefreshing(true);
    try {
      const next = await apiGet<State>(path(caseId), workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
      setState(next); setError("");
      if (showConfirmation) setRefreshNotice(next.ready
        ? "Readiness checked. The workflow can now be generated."
        : `Readiness checked. ${next.missingInputs.length} action ${next.missingInputs.length === 1 ? "is" : "items are"} still required.`);
      return next;
    }
    catch (e) {
      setRefreshNotice("");
      setError(e instanceof ApiClientError && e.status === 401
        ? "Your development session expired after the API restarted. Sign in again, then refresh readiness."
        : e instanceof Error ? e.message : "Readiness could not be checked.");
      return null;
    }
    finally { setRefreshing(false); }
  }
  useEffect(() => { const initial=window.setTimeout(()=>void refresh(),0); const focus = () => void refresh(); window.addEventListener("focus", focus);
    return () => { window.clearTimeout(initial); window.removeEventListener("focus", focus); }; }, [caseId]); // eslint-disable-line react-hooks/exhaustive-deps
  async function act(approve: boolean) {
    if (!state) return;
    setBusy(true); setError("");
    try {
      // Send the displayed revisions. The server rejects changes since preview, rather than approving a newer plan.
      const next = await apiPost<State>(approve ? `${path(caseId)}/${state.activePlan!.id}/approve` : `${path(caseId)}/generate`,
        approve ? { verifiedFactSnapshotId: state.snapshotId, expectedCaseRevision: state.caseRevision, expectedPlanRevision: state.activePlan!.revision }
          : { verifiedFactSnapshotId: state.snapshotId, expectedCaseRevision: state.caseRevision,
            expectedPlanId: state.activePlan?.id, expectedPlanRevision: state.activePlan?.revision, revisionReason: reason || null },
        workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
      setState(next); setReason("");
    } catch (e) { await refresh(); setError(e instanceof Error ? e.message : "The plan action was rejected."); }
    finally { setBusy(false); }
  }
  async function addInstitution(institution: string, why: string, ruleIds: string[] = []) {
    if (!state || !canSubmitAddition(institution, why)) return;
    setBusy(true); setError("");
    try {
      // A governed revision: a new draft plan that records who added what and why. It still needs approval.
      const next = await apiPost<State>(addInstitutionPath(caseId), addInstitutionBody(state, institution, why, ruleIds),
        workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"));
      setState(next); setPick(""); setPickReason("");
    } catch (e) { await refresh(); setError(e instanceof Error ? e.message : "The institution could not be added."); }
    finally { setBusy(false); }
  }
  const canGenerate = state?.snapshotId && state.missingInputs.every(m => m.startsWith("The active workflow plan is stale"));
  const active = state?.activePlan;
  const resolvedDs=dsName(active);
  const displayedStages=active?.stages.filter((stage,index,all)=>all.findIndex(item=>item.institution===stage.institution)===index) || [];
  return <section aria-label="Workflow Plan" className={styles.workspace}>
    <header className={styles.hero}>
      <div><p className={styles.eyebrow}>GOVERNED APPROVAL ROUTE</p><h2>{state?.ready ? "Your approval workflow is ready" : "Approval workflow plan"}</h2>
      <p>Generated from the verified land location, proposed use and applicable routing policy.</p></div>
      {state && <div className={styles.caseMeta}><span>Case</span><strong>{caseId}</strong><span>Revision {state.caseRevision}</span></div>}
    </header>
    {error && <p role="alert">{error}</p>}
    {refreshNotice && <p className={styles.notice} role="status">{refreshNotice}</p>}
    {!state && !error && <p>Loading planning readiness…</p>}
    {state && <>
      {state.missingInputs.length > 0 && <div className={styles.notice} role="status"><strong>Action needed</strong><ul>{state.missingInputs.map(m => <li key={m}>{m}</li>)}</ul></div>}
      <div className={styles.layout}>
        <main className={styles.routeCard}>
          <div className={styles.cardHeading}><div><h3>Generated approval route</h3><p>{active ? `${displayedStages.length} unique institutions selected.` : "Generate the first governed route."}</p></div>
            <span className={`${styles.badge} ${state.ready ? styles.ready : styles.pending}`}>{state.ready ? "Ready" : "Needs action"}</span></div>
          {active ? <ol className={styles.timeline}>{displayedStages.map((stage,index)=><li key={stage.id} className={styles.stage}>
            <span className={styles.marker}>{index+1}</span><div><h4>{stage.institution==="DS" && resolvedDs ? `${resolvedDs} Divisional Secretariat` : displayInstitution(stage.institution)}</h4>
            <p><strong>Evidence:</strong> {additionLabel(stage.explanation) ?? simpleEvidence(stage,resolvedDs)}</p><div className={styles.stageMeta}><span>{stage.type === "FinalDecision" ? "Final decision" : "Review"}</span>
              {stage.dependencies.length > 1 && <span>Joins {stage.dependencies.length} parallel reviews</span>}
              {stage.code.startsWith("EXTERNAL_") && <span>External agency</span>}
              {additionLabel(stage.explanation) && <span>Added by DS</span>}</div></div></li>)}</ol>
          : <p className={styles.empty}>No workflow has been generated yet.</p>}
        </main>
        <aside className={styles.summaryCard}>
          <h3>Workflow summary</h3>
          <dl><div><dt>Status</dt><dd>{active?.status || "Not generated"}</dd></div><div><dt>Approval institutions</dt><dd>{displayedStages.length}</dd></div>
            <div><dt>Divisional Secretariat</dt><dd>{resolvedDs || "Not resolved"}</dd></div>
            <div><dt>Routing policy</dt><dd>{active ? `${active.ruleIdentifier} / ${active.ruleVersion}` : "—"}</dd></div>
            <div><dt>Verified snapshot</dt><dd className={styles.compact}>{state.snapshotId || "Not linked"}</dd></div></dl>
          {active && <><h4>Key routing decisions</h4><ul className={styles.decisions}>
            <li>DS review starts the route.</li><li>Applicable agencies follow DS.</li><li>Survey follows all agency reviews.</li>
            <li>{active.stages.some(s=>s.institution==="PROVINCIAL_LC") ? "Provincial route selected." : "Inter-provincial route selected."}</li>
          </ul></>}
          <Button onClick={() => void refresh(true)} disabled={busy || refreshing}>{refreshing ? "Checking…" : "Refresh readiness"}</Button>
        </aside>
      </div>
      {state.addition && <p className={styles.notice} role="status" data-testid="plan-addition-status">{state.addition.message}</p>}
      {state.suggestions && state.suggestions.length > 0 && <SuggestedInstitutions caseId={caseId} suggestions={state.suggestions}
        canAdd={state.addition?.allowed === true} busy={busy}
        onAdd={suggestion => addInstitution(suggestion.institution, planAdditionReason(suggestion), suggestion.ruleIds)} />}
      {state.addition?.allowed && state.addableInstitutions && state.addableInstitutions.length > 0 && <section aria-label="Add an institution" className={styles.controls}>
        <h3>Add an institution to this plan</h3>
        <label>Institution <select value={pick} onChange={e => setPick(e.target.value)}>
          <option value="">Choose an institution…</option>
          {state.addableInstitutions.map(code => <option key={code} value={code}>{institutionLabel(code)}</option>)}</select></label>
        <label>Reason (required) <input value={pickReason} maxLength={400} onChange={e => setPickReason(e.target.value)} /></label>
        <Button disabled={busy || !canSubmitAddition(pick, pickReason)} onClick={() => void addInstitution(pick, pickReason)}>Add to workflow</Button>
        <p><small>The institution joins the external reviews and the plan then needs approval again.</small></p>
      </section>}
      <section className={styles.controls} aria-label="Workflow plan controls">
        {active && <label>Reason for governed revision <input value={reason} maxLength={500} onChange={e => setReason(e.target.value)} /></label>}
        <div><Button disabled={busy || !canGenerate || (!!active && !reason.trim())} onClick={() => void act(false)}>{active ? "Generate governed revision" : "Generate workflow"}</Button>
        <Button disabled={busy || !state.canApprove} onClick={() => void act(true)}>Approve displayed plan</Button></div>
        {!state.canApprove && active?.status === "Draft" && <p>Approval requires current inputs and verified case-scoped WorkflowPlanApprover authority.</p>}
        {active && <details><summary>Technical plan details and required evidence</summary><p>Plan <code>{active.id}</code> · binding <code>{active.binding}</code></p>
          {active.revisionReason && <p>Revision reason: {active.revisionReason}</p>}<ul>{active.requiredEvidence.map(e=><li key={e}>{e}</li>)}</ul></details>}
      </section>
    </>}
  </section>;
}
