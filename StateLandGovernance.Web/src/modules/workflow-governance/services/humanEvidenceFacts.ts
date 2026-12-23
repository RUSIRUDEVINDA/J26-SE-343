/**
 * Which proposal facts an officer may record from the PDF when the extractor produced nothing.
 *
 * Any of the 17 canonical proposal facts may be recorded. The server already accepts all 17
 * (CasesController.HumanEvidence.cs), so this list only decides which inventory rows are OFFERED
 * to HumanEvidenceWorkspace. It never supplies, guesses or pre-fills a value: the officer must
 * still enter the value, the PDF page, the exact quote and a reason, and the server checks the
 * quote against the run's OCR text for that page.
 */

/**
 * The value kind used for each fact when the officer records it. It is the same kind the
 * extractor assigns to the fact (document-intelligence-service/app/semantic/catalog.py), so a
 * human-recorded value reaches downstream normalizers in the same form as a machine value.
 * Free text is used for every fact because the PDF wording ("5,000,000", "2A 1R 10P", "30 years")
 * is not in the strict canonical form that the Decimal and Integer kinds require.
 */
export type HumanEvidenceValueKind = "Text" | "Identifier" | "Integer" | "Decimal" | "Date" | "Boolean";

export const humanEvidenceValueKinds = {
  applicant_name: "Text",
  applicant_type: "Text",
  project_title: "Text",
  project_purpose: "Text",
  land_location: "Text",
  district: "Text",
  divisional_secretariat_division: "Text",
  land_extent: "Text",
  land_extent_unit: "Text",
  requested_lease_period: "Text",
  proposed_land_use: "Text",
  investment_amount: "Text",
  investment_currency: "Text",
  expected_employment: "Text",
  project_description: "Text",
  supporting_document_references: "Text",
  legal_statutory_basis: "Text",
} as const satisfies Record<string, HumanEvidenceValueKind>;

export const humanEvidenceFactCodes = Object.keys(humanEvidenceValueKinds) as Array<keyof typeof humanEvidenceValueKinds>;

/** Only rows with no machine candidate qualify; anything extracted goes through normal verification. */
const recordableStatuses: readonly string[] = ["NoCandidate", "Unavailable"];

export type HumanEvidenceField = {
  factCode: string;
  displayName: string;
  status: string;
  /** The default value type for this fact. It comes from the table above, never from the row. */
  valueKind: HumanEvidenceValueKind;
};

type InventoryRow = { factCode: string; displayName: string; status: string };

export function humanEvidenceValueKind(factCode: string): HumanEvidenceValueKind | undefined {
  return Object.prototype.hasOwnProperty.call(humanEvidenceValueKinds, factCode)
    ? humanEvidenceValueKinds[factCode as keyof typeof humanEvidenceValueKinds]
    : undefined;
}

export function humanEvidenceFields(inventory: readonly InventoryRow[] | null | undefined): HumanEvidenceField[] {
  const offered: HumanEvidenceField[] = [];
  for (const row of inventory ?? []) {
    const valueKind = humanEvidenceValueKind(row.factCode);
    if (!valueKind || !recordableStatuses.includes(row.status)) continue;
    // Copy only the display fields so no extracted or preferred value can reach the form.
    offered.push({ factCode: row.factCode, displayName: row.displayName, status: row.status, valueKind });
  }
  return offered;
}
