"use client";

import { useState } from "react";
import { ApiClientError, apiGet, apiPost } from "../../../lib/apiClient";
import { readDevelopmentSession } from "../../../lib/developmentSession";
import {
  answerKeys, buildInput, emptyForm, fromInput, listKeys,
  type AnswerKey, type EvidenceForm, type ListKey, type ReviewInput,
} from "../services/caseEvidenceReview";
import styles from "./ManualEvidenceVerification.module.css";

interface ReviewResponse {
  review: { revision: number; createdAtUtc: string; input: ReviewInput } | null;
  missing: string[] | null;
  component1?: { hasOverlappingParcels: boolean; competingRequests: number } | null;
}

const answerLabels: Record<AnswerKey, string> = {
  legalDispute: "Verified legal dispute",
  unauthorizedOccupation: "Unauthorised occupation",
  objection: "Objection received",
  familyOrInheritanceClaim: "Family or inheritance claim",
  priorActivity: "Documented prior activity on the land",
};

const lists: Record<ListKey, { label: string; fields: [string, string, string][] }> = {
  complaints: { label: "Complaints about this land", fields: [["complaintId", "Complaint reference", "text"], ["category", "Category", "text"], ["summary", "Summary", "text"], ["verificationStatus", "Verification status", "text"], ["receivedAtUtc", "Received on", "date"]] },
  adjacentLeases: { label: "Adjacent leases", fields: [["leaseReference", "Lease reference", "text"], ["parcelCadastralNumber", "Parcel cadastral number", "text"], ["lesseeName", "Lessee", "text"], ["currentStatus", "Status", "text"], ["proximityDistanceMeters", "Distance (m)", "number"]] },
  spatialConstraints: { label: "Spatial constraints", fields: [["constraintType", "Type", "text"], ["severity", "Severity", "text"], ["description", "Description", "text"]] },
};

const uuid = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

function requestInit(): RequestInit {
  const session = readDevelopmentSession();
  return session ? { headers: { Authorization: `Bearer ${session.accessToken}` } } : {};
}

function explain(error: unknown): string {
  if (!(error instanceof ApiClientError)) return "The service could not be reached.";
  if (error.status === 403) return "Only the officer assigned to this case can read or record its evidence.";
  return error.message;
}

export function CaseEvidenceReviewForm({ initialCaseId, initialParcelId }: { initialCaseId: string; initialParcelId: string }) {
  const [caseId, setCaseId] = useState(initialCaseId);
  const [parcelId, setParcelId] = useState(initialParcelId);
  const [form, setForm] = useState<EvidenceForm>(emptyForm);
  const [loaded, setLoaded] = useState<ReviewResponse | null>(null);
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  const path = `/api/governance-intelligence/cases/${caseId.trim()}/parcels/${parcelId.trim()}/evidence-review`;

  async function load() {
    if (!uuid.test(caseId.trim()) || !uuid.test(parcelId.trim())) return setMessage("Enter the case id and the confirmed parcel id.");
    setBusy(true); setMessage("");
    try {
      const response = await apiGet<ReviewResponse>(path, requestInit(), "none");
      setLoaded(response);
      setForm(response.review ? fromInput(response.review.input) : emptyForm());
    } catch (error) { setLoaded(null); setMessage(explain(error)); }
    finally { setBusy(false); }
  }

  async function save() {
    setBusy(true); setMessage("");
    try {
      const saved = await apiPost<ReviewResponse>(path, buildInput(form, loaded?.review?.revision ?? 0), requestInit(), "none");
      setLoaded({ ...saved, component1: loaded?.component1 });
      setMessage(saved.missing?.length
        ? `Saved as revision ${saved.review?.revision}. Screening stays blocked until these are checked: ${saved.missing.join(", ")}.`
        : `Saved as revision ${saved.review?.revision}. The review is complete.`);
    } catch (error) { setMessage(explain(error)); }
    finally { setBusy(false); }
  }

  const answer = (key: AnswerKey, change: Partial<EvidenceForm["answers"][AnswerKey]>) =>
    setForm(current => ({ ...current, answers: { ...current.answers, [key]: { ...current.answers[key], ...change } } }));
  const list = (key: ListKey, change: Partial<EvidenceForm["lists"][ListKey]>) =>
    setForm(current => ({ ...current, lists: { ...current.lists, [key]: { ...current.lists[key], ...change } } }));

  return (
    <section className={styles.panel}>
      <h2>Case evidence review</h2>
      <p>Record what you checked before screening. &quot;Not checked&quot; is never treated as &quot;no&quot;.</p>
      <fieldset>
        <label>Case id<input value={caseId} onChange={event => { setCaseId(event.target.value); setLoaded(null); }} /></label>
        <label>Confirmed parcel id<input value={parcelId} onChange={event => { setParcelId(event.target.value); setLoaded(null); }} /></label>
        <button type="button" disabled={busy} onClick={load}>Load review</button>
      </fieldset>
      {message && <p className={styles.feedback} role="status">{message}</p>}
      {loaded && (
        <>
          <p>{loaded.review ? `Latest saved review: revision ${loaded.review.revision}.` : "No review has been saved for this case and parcel."}</p>
          <p>From Component 1: {loaded.component1
            ? `${loaded.component1.hasOverlappingParcels ? "the parcel overlaps another parcel" : "no parcel overlap found"}; ${loaded.component1.competingRequests} open competing request(s).`
            : "records could not be read. This is not the same as finding nothing."}</p>
          {answerKeys.map(key => (
            <fieldset key={key}>
              <legend>{answerLabels[key]}</legend>
              <label>Answer
                <select value={form.answers[key].value} onChange={event => answer(key, { value: event.target.value as "" | "yes" | "no" })}>
                  <option value="">Not checked</option><option value="yes">Yes</option><option value="no">No</option>
                </select>
              </label>
              <label>Source reference<input maxLength={500} value={form.answers[key].source} onChange={event => answer(key, { source: event.target.value })} /></label>
            </fieldset>
          ))}
          {listKeys.map(key => (
            <fieldset key={key}>
              <legend>{lists[key].label}</legend>
              <label><input type="checkbox" checked={form.lists[key].checked} onChange={event => list(key, { checked: event.target.checked, items: event.target.checked ? form.lists[key].items : [] })} />I have checked this. An empty list means none were found.</label>
              {form.lists[key].checked && (
                <>
                  <label>Source reference<input maxLength={500} value={form.lists[key].source} onChange={event => list(key, { source: event.target.value })} /></label>
                  {form.lists[key].items.map((item, index) => (
                    <article key={index}>
                      {lists[key].fields.map(([name, label, type]) => (
                        <label key={name}>{label}<input type={type} value={item[name] ?? ""} onChange={event => list(key, { items: form.lists[key].items.map((other, i) => i === index ? { ...other, [name]: event.target.value } : other) })} /></label>
                      ))}
                      <button type="button" onClick={() => list(key, { items: form.lists[key].items.filter((_, i) => i !== index) })}>Remove entry</button>
                    </article>
                  ))}
                  <button type="button" onClick={() => list(key, { items: [...form.lists[key].items, {}] })}>Add entry</button>
                </>
              )}
            </fieldset>
          ))}
          <button type="button" disabled={busy} onClick={save}>Save review</button>
        </>
      )}
    </section>
  );
}
