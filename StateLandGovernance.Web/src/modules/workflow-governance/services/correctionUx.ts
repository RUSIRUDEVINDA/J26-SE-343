export type CorrectionStatusItem = { status: string };

export function suggestedApplicantInstruction(name: string): string {
  const value = name.toLowerCase();
  if (value.includes("land location")) return "Please confirm the exact location of the proposed land.";
  if (value.includes("raw material costs")) return "Please provide the expected raw material or operating supply costs, or explain why this does not apply.";
  if (value.includes("raw material sources")) return "Please state where the required materials or operational supplies will be obtained, or explain why this does not apply.";
  if (value.includes("business registration")) return "Please provide the business registration details, or explain why business registration does not apply.";
  if (value.includes("environmental")) return "Please provide a short description of the expected environmental impact.";
  if (value.includes("building")) return `Please provide the requested ${name.toLowerCase()}, or explain why this does not apply.`;
  return `Please provide the missing ${name.toLowerCase()}, or explain why it does not apply.`;
}

export function applicantFacingInstruction(name: string, instruction: string): string {
  const technical = /grounding|confidence|evaluator|officer (must|resolution|required)|exact page|machine/i;
  return technical.test(instruction) ? suggestedApplicantInstruction(name) : instruction;
}

export function applicantCorrectionStatus(status: string): string {
  if (status === "Pending") return "Action Required";
  if (status === "SubmittedAwaitingReview") return "Under Review";
  if (status === "AcceptedAwaitingReassessment") return "Accepted";
  if (status === "ChangesRequested") return "More information required";
  return status;
}

export function correctionPackageStatus(items: CorrectionStatusItem[]): string {
  if (items.length === 0) return "No requests";
  if (items.every((item) => item.status === "AcceptedAwaitingReassessment")) return "Resolved";
  if (items.some((item) => item.status === "ChangesRequested") || items.some((item) => item.status === "AcceptedAwaitingReassessment")) return "Partially Resolved";
  const submitted = items.filter((item) => item.status === "SubmittedAwaitingReview").length;
  if (submitted === items.length) return "Under Review";
  if (submitted > 0) return "Partially Submitted";
  return "Waiting for Applicant";
}
