export type ProposalObservation = {
  requirementId: string;
  state: string;
  pageNumber?: number | null;
  textSpan?: string | null;
  evidenceReference?: string | null;
  explanation?: string | null;
};

export type ProposalRequirement = { id: string; displayName: string; applicabilityContext?: string };
export type AcceptedCorrectionReference = {
  status: string;
  requiredAction: string;
  requiredSectionId?: string | null;
};
export type EffectiveProposalObservation = ProposalObservation & {
  effectiveState: string;
  resolvedFrom?: string;
};

export function projectEffectiveProposalReview(
  requirements: ProposalRequirement[],
  observations: ProposalObservation[],
  corrections: AcceptedCorrectionReference[],
) {
  const acceptedSections = new Set(corrections
    .filter(item => item.status === "AcceptedAwaitingReassessment" && item.requiredAction === "ReviseProposal" && item.requiredSectionId)
    .map(item => item.requiredSectionId!.toLocaleLowerCase()));
  const byId = new Map(observations.map(item => [item.requirementId, item]));
  const rows: EffectiveProposalObservation[] = requirements.map(requirement => {
    const observation = byId.get(requirement.id) || { requirementId: requirement.id, state: "Uncertain", explanation: "" };
    const accepted = acceptedSections.has(requirement.id.toLocaleLowerCase());
    const resolved = accepted && (observation.state === "Missing" || observation.state === "Uncertain");
    return { ...observation, effectiveState: resolved ? "Resolved" : observation.state, ...(resolved ? { resolvedFrom: observation.state } : {}) };
  });
  const counts = {
    total: rows.length,
    satisfied: rows.filter(row => row.effectiveState === "Present").length,
    resolved: rows.filter(row => row.effectiveState === "Resolved").length,
    missing: rows.filter(row => row.effectiveState === "Missing").length,
    needsReview: rows.filter(row => row.effectiveState === "Uncertain").length,
  };
  return { rows, counts };
}

export function matchesEffectiveProposalFilter(state: string, filter: "All" | "Needs review" | "Missing" | "Reviewed") {
  if (filter === "All") return true;
  if (filter === "Missing") return state === "Missing";
  if (filter === "Needs review") return state === "Uncertain";
  return state === "Present" || state === "Resolved";
}
