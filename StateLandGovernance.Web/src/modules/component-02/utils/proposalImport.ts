export const MAX_PROPOSAL_JSON_BYTES = 250_000;
export const budgetKeys = ["initialInvestment", "ownFunding", "monthlySales", "monthlyProductionCosts", "monthlyOperatingCosts", "monthlyLeasePayment"] as const;

function object(value: unknown, name: string): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) throw new Error(`${name} must be a JSON object.`);
  return value as Record<string, unknown>;
}

function text(value: unknown, name: string, limit: number): string {
  if (typeof value !== "string" || value.length > limit) throw new Error(`${name} must be text of at most ${limit} characters.`);
  return value.trim();
}

export function parseProposalImport(source: string, allowedFactKeys: string[]) {
  if (new TextEncoder().encode(source).length > MAX_PROPOSAL_JSON_BYTES) throw new Error("Choose a JSON file smaller than 250 KB.");
  let parsed: unknown;
  try { parsed = JSON.parse(source); } catch { throw new Error("This file is not valid JSON. Choose a proposal input JSON file."); }
  const data = object(parsed, "Proposal");
  const allowed = new Set(["schemaVersion", "sampleNotice", "applicationId", "projectName", "purpose", "language", "facts", "budget", "useAi"]);
  for (const key of Object.keys(data)) if (!allowed.has(key)) throw new Error(`Unsupported proposal field: ${key}. Financial evidence cannot be imported here.`);
  if (data.schemaVersion !== 1) throw new Error("Unsupported schemaVersion. Use version 1.");
  if (data.sampleNotice !== undefined) text(data.sampleNotice, "sampleNotice", 2000);
  if (data.useAi !== undefined && typeof data.useAi !== "boolean") throw new Error("useAi must be a boolean.");
  const applicationId = text(data.applicationId, "applicationId", 120);
  const projectName = text(data.projectName, "projectName", 200);
  const purpose = text(data.purpose, "purpose", 2000);
  if (!applicationId || !projectName || !purpose) throw new Error("Application reference, project name and purpose are required.");
  if (data.language !== "en" && data.language !== "si") throw new Error("language must be en or si.");
  const factsData = object(data.facts, "facts");
  const knownFacts = new Set(allowedFactKeys);
  const facts: Record<string, string> = {};
  for (const [key, value] of Object.entries(factsData)) {
    if (!knownFacts.has(key)) throw new Error(`Unknown Department field: ${key}.`);
    facts[key] = text(value, `facts.${key}`, 4000);
  }
  const budgetData = object(data.budget, "budget");
  const budget: Record<string, string> = {};
  for (const [key, value] of Object.entries(budgetData)) {
    if (!budgetKeys.some(known => known === key)) throw new Error(`Unknown budget field: ${key}.`);
    if (value === null || value === "") { budget[key] = ""; continue; }
    if ((typeof value !== "number" && typeof value !== "string") || (typeof value === "string" && !value.trim()) || !Number.isFinite(Number(value)) || Number(value) < 0 || Number(value) > 1_000_000_000_000) throw new Error(`budget.${key} must be a non-negative amount up to 1000000000000, or null for unknown.`);
    budget[key] = String(Number(value));
  }
  // Importing fills inputs only. AI remains an explicit choice in the form.
  return { input: { applicationId, projectName, facts, budget, language: data.language, useAi: false }, purpose,
    sampleNotice: typeof data.sampleNotice === "string" ? data.sampleNotice : null };
}
