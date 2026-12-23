/**
 * Which proposal facts an officer may record from the PDF when the extractor produced nothing.
 *
 * These are the facts that C4 screening or workflow routing needs. The helper only decides which
 * inventory rows are OFFERED to HumanEvidenceWorkspace. It never supplies, guesses or pre-fills a
 * value: the officer must still enter the value, the PDF page, the exact quote and a reason, and
 * the server checks the quote against the run's OCR text for that page.
 */
export const humanEvidenceFactCodes = [
  "investment_amount",
  "investment_currency",
  "proposed_land_use",
  "divisional_secretariat_division",
  "land_location",
] as const;

/** Only rows with no machine candidate qualify; anything extracted goes through normal verification. */
const recordableStatuses: readonly string[] = ["NoCandidate", "Unavailable"];

export type HumanEvidenceField = { factCode: string; displayName: string; status: string };

type InventoryRow = { factCode: string; displayName: string; status: string };

export function humanEvidenceFields(inventory: readonly InventoryRow[] | null | undefined): HumanEvidenceField[] {
  return (inventory ?? [])
    .filter((row) => (humanEvidenceFactCodes as readonly string[]).includes(row.factCode) && recordableStatuses.includes(row.status))
    // Copy only the three display fields so no extracted or preferred value can reach the form.
    .map(({ factCode, displayName, status }) => ({ factCode, displayName, status }));
}
