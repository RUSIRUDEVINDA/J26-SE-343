import assert from "node:assert/strict";
import test from "node:test";
import { projectEffectiveProposalReview, matchesEffectiveProposalFilter } from "../../src/modules/workflow-governance/services/effectiveProposalReview";
import { canOpenCaseReviewStep, isScreeningAcknowledgementCurrent } from "../../src/modules/workflow-governance/services/caseReviewFlow";

const requirements = Array.from({ length: 37 }, (_, index) => ({ id: `requirement-${index + 1}`, displayName: `Requirement ${index + 1}` }));
const observations = requirements.map((requirement, index) => ({ requirementId: requirement.id, state: index < 33 ? "Present" : "Missing" }));
const accepted = requirements.slice(33).map(requirement => ({ status: "AcceptedAwaitingReassessment", requiredAction: "ReviseProposal", requiredSectionId: requirement.id }));
const baseProgress = { factsComplete: true, completenessComplete: true, correctionsResolved: true, screeningPassed: false };

test("accepted applicant corrections resolve effective findings without changing original assessment", () => {
  const result = projectEffectiveProposalReview(requirements, observations, accepted);
  assert.deepEqual(result.counts, { total: 37, satisfied: 33, resolved: 4, missing: 0, needsReview: 0 });
  assert.ok(result.rows.slice(33).every(row => row.effectiveState === "Resolved" && row.resolvedFrom === "Missing"));
  assert.ok(observations.slice(33).every(row => row.state === "Missing"));
  assert.equal(result.rows.filter(row => matchesEffectiveProposalFilter(row.effectiveState, "Missing")).length, 0);
  assert.equal(result.rows.filter(row => matchesEffectiveProposalFilter(row.effectiveState, "Reviewed")).length, 37);
  assert.equal(canOpenCaseReviewStep("screening", baseProgress), true);
  assert.equal(isScreeningAcknowledgementCurrent(true, baseProgress), true);
});

test("partially accepted corrections leave rejected items missing and screening locked", () => {
  const corrections = [...accepted.slice(0, 3), { status: "ChangesRequested", requiredAction: "ReviseProposal", requiredSectionId: requirements[36].id }];
  const result = projectEffectiveProposalReview(requirements, observations, corrections);
  assert.deepEqual(result.counts, { total: 37, satisfied: 33, resolved: 3, missing: 1, needsReview: 0 });
  assert.equal(result.rows.filter(row => matchesEffectiveProposalFilter(row.effectiveState, "Missing")).length, 1);
  assert.equal(canOpenCaseReviewStep("screening", { ...baseProgress, correctionsResolved: false }), false);
  assert.equal(isScreeningAcknowledgementCurrent(true, { ...baseProgress, correctionsResolved: false }), false);
});
