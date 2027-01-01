"use client";

import { useState, type FormEvent } from "react";
import { Button } from "@/shared/components/Button";
import { StatusBadge } from "@/shared/components/StatusBadge";
import { formatGovernanceTime } from "../adapters/presentation";
import {
  describeGovernanceRequestError,
  explainGovernance,
  GovernanceMalformedResponseError,
  type GovernanceEvaluationRequest,
  type GovernanceExplanationResponse,
} from "../services/governanceService";
import {
  getStructuredEvaluationPreset,
  PROPOSAL_PRESET_LIST,
  PROPOSAL_PRESETS,
  type ProposalPresetKey,
} from "../services/proposalPresets";
import styles from "./GovernanceWorkspace.module.css";

type EvaluationKind = "explain";
type EvaluationResponse = GovernanceExplanationResponse;

const specifications: Record<EvaluationKind, { path: string; label: string; guidance: string }> = {
  explain: {
    path: "/api/governance-intelligence/explain",
    label: "Governance explanation",
    guidance: "Input JSON: subjectId and optional complianceEvidence, conflictEvidence and riskEvidence summaries from the published DTO.",
  },
};

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function parseRequest(actionName: string, inputText: string, kind: EvaluationKind): GovernanceEvaluationRequest {
  const input: unknown = JSON.parse(inputText);
  if (!isRecord(input)) throw new Error("Input must be a JSON object.");
  const record = input;
  if (!actionName.trim()) throw new Error("Action name is required.");
  if (typeof record.subjectId !== "string" || !record.subjectId.trim()) {
    throw new Error("Input must include a non-empty subjectId.");
  }
  if (kind === "explain") {
    const evidence = ["complianceEvidence", "conflictEvidence", "riskEvidence"];
    if (!evidence.every(key => record[key] === undefined || record[key] === null || (typeof record[key] === "object" && !Array.isArray(record[key])))) {
      throw new Error("Explanation evidence fields must be objects or null.");
    }
  }
  return { actionName: actionName.trim(), input: record };
}

export function StructuredEvaluation({ capability }: { capability: EvaluationKind }) {
  const spec = specifications[capability];
  const initialPreset = getStructuredEvaluationPreset(capability, "proposal-3");
  const [selectedPreset, setSelectedPreset] = useState<ProposalPresetKey>("proposal-3");
  const [actionName, setActionName] = useState(initialPreset.actionName);
  const [input, setInput] = useState(initialPreset.inputJson);
  const [pending, setPending] = useState(false);
  const [result, setResult] = useState<EvaluationResponse | null>(null);
  const [error, setError] = useState<string | null>(null);

  function applyPreset(presetKey: ProposalPresetKey) {
    const next = getStructuredEvaluationPreset(capability, presetKey);
    setSelectedPreset(presetKey);
    setActionName(next.actionName);
    setInput(next.inputJson);
    setResult(null);
    setError(null);
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (pending) return;

    let request: GovernanceEvaluationRequest;
    try {
      request = parseRequest(actionName, input, capability);
    } catch (parseError) {
      setError(parseError instanceof SyntaxError ? "Input must be valid JSON. No evaluation was submitted." : describeGovernanceRequestError(parseError));
      setResult(null);
      return;
    }

    setPending(true);
    setError(null);
    setResult(null);
    try {
      setResult(await explainGovernance(request));
    } catch (requestError) {
      setError(describeGovernanceRequestError(requestError));
    } finally {
      setPending(false);
    }
  }

  const activeMeta = PROPOSAL_PRESETS[selectedPreset];

  return <>
    <p className={styles.muted}>Published route: <code>{spec.path}</code>. This is a user-initiated ASP.NET Core evaluation. It records a new evaluation; it does not retrieve history or act on a workflow. No automatic retry is performed.</p>
    <div className={styles.notice} style={{ marginBottom: "1rem" }}>
      <strong>Select a Proposal Example to auto-fill input:</strong>
      <div className={styles.actions} style={{ marginTop: "0.5rem" }}>
        {PROPOSAL_PRESET_LIST.map(preset => (
          <Button
            key={preset.key}
            type="button"
            variant={selectedPreset === preset.key ? "primary" : "secondary"}
            onClick={() => applyPreset(preset.key)}
            disabled={pending}
          >
            {preset.shortLabel}
          </Button>
        ))}
      </div>
      <p className={styles.muted} style={{ marginTop: "0.5rem", marginBottom: 0 }}>
        <strong>{activeMeta.title}:</strong> {activeMeta.summary}
      </p>
    </div>
    <form onSubmit={submit} aria-busy={pending}>
      <div className={styles.field}>
        <label htmlFor={`${capability}-action-name`}>Action name</label>
        <input id={`${capability}-action-name`} value={actionName} onChange={event => setActionName(event.target.value)} required disabled={pending} />
      </div>
      <div className={styles.field}>
        <label htmlFor={`${capability}-input`}>Evaluation input (JSON)</label>
        <textarea id={`${capability}-input`} value={input} onChange={event => setInput(event.target.value)} required disabled={pending} aria-describedby={`${capability}-input-guidance`} style={{ minHeight: "220px", fontFamily: "monospace", fontSize: "0.82rem" }} />
      </div>
      <p id={`${capability}-input-guidance`} className={styles.muted}>{spec.guidance}</p>
      <Button type="submit" disabled={pending}>{pending ? "Evaluating…" : `Run ${spec.label.toLowerCase()}`}</Button>
    </form>
    {error && <div className={styles.notice} role="alert"><strong>{spec.label} unavailable</strong><p>{error}</p></div>}
    {result && <EvaluationResult kind={capability} result={result} />}
    <p className={styles.muted}>Results are advisory. They are not a legal conclusion, a final lease decision, evidence that an allegation is true, or proof of misconduct.</p>
  </>;
}

function EvaluationResult({ kind, result }: { kind: EvaluationKind; result: EvaluationResponse }) {
  if (kind === "explain" && "explanations" in result) {
    return <section aria-live="polite">
      <h3>Live explanation</h3>
      <StatusBadge tone={result.requiresHumanReview ? "warning" : "neutral"}>{result.overallSeverity}</StatusBadge>
      <dl className={styles.facts}>
        <dt>Explanation ID</dt><dd>{result.explanationId}</dd>
        <dt>Subject</dt><dd>{result.subjectId}</dd>
        <dt>Human review required</dt><dd>{result.requiresHumanReview ? "Yes" : "No"}</dd>
        <dt>Evaluated at</dt><dd>{formatGovernanceTime(result.evaluationTimestamp)}</dd>
        <dt>Plain-language source</dt><dd>{result.plainLanguageEnhancement?.applied
          ? `${result.plainLanguageEnhancement.provider} · ${result.plainLanguageEnhancement.model} · ${result.plainLanguageEnhancement.promptVersion}`
          : `Deterministic fallback · ${result.plainLanguageEnhancement?.status ?? "Not reported"}`}</dd>
      </dl>
      {result.explanations.length === 0 ? <p>No explanation items were returned.</p> : result.explanations.map(item => <article className={styles.notice} key={item.itemId}>
        <h4>{item.title}</h4><p>{item.plainLanguageExplanation}</p>
        <dl className={styles.facts}>
          <dt>Reason code</dt><dd>{item.reasonCode}</dd><dt>Source engine</dt><dd>{item.sourceEngine}</dd>
          <dt>Outcome / severity</dt><dd>{item.outcomeStatus} / {item.severity}</dd>
          <dt>Evidence</dt><dd>{item.evidenceSummaries.join("; ") || "None supplied"}</dd>
          <dt>Recommended action</dt><dd>{item.recommendedAction}</dd>
          <dt>Human attention required</dt><dd>{item.requiresHumanAttention ? "Yes" : "No"}</dd>
        </dl>
      </article>)}
      <p>{result.disclaimer}</p>
    </section>;
  }
  throw new GovernanceMalformedResponseError();
}
