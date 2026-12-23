/**
 * Turns the missing-input sentences that C3's screening service returns into plain language for the
 * officer, and says who must supply each one. The matching is on the server's own wording
 * (CaseScreeningService.cs and ConsolidatedCaseScreeningAdapter.cs); a sentence that matches no rule
 * is still shown word for word, so nothing the server says is ever hidden or invented.
 */

export type MissingInputOwner = "C1" | "C4" | "Officer" | "C3";

export const missingInputOwnerLabels: Record<MissingInputOwner, string> = {
  Officer: "DS officer",
  C1: "C1 spatial team",
  C4: "C4 governance team",
  C3: "This case (C3)",
};

/** Display order: what the officer can do first, then what other teams must supply. */
export const missingInputOwnerOrder: readonly MissingInputOwner[] = ["Officer", "C3", "C1", "C4"];

export type DescribedMissingInput = {
  owner: MissingInputOwner;
  title: string;
  whatToDo: string;
  /** The server's sentence, unchanged. */
  original: string;
};

const factNames: Record<string, string> = {
  applicant_name: "Applicant name",
  proposed_land_use: "Proposed land use",
  land_extent: "Land extent",
  land_extent_unit: "Land extent unit",
  requested_lease_period: "Requested lease period",
  investment_amount: "Investment amount",
  investment_currency: "Investment currency",
  district: "District",
  divisional_secretariat_division: "Divisional Secretariat division",
};

type Rule = { test: RegExp; build: (match: RegExpMatchArray, original: string) => Omit<DescribedMissingInput, "original"> };

// Order matters: the first rule that matches wins.
const rules: readonly Rule[] = [
  {
    test: /requires the verified fact '([a-z_]+)'/i,
    build: (match) => {
      const code = match[1].toLowerCase();
      const name = factNames[code] ?? code;
      const investment = code === "investment_amount" || code === "investment_currency";
      return {
        owner: "Officer",
        title: `${name} is not verified`,
        whatToDo: investment
          ? "Find it in the proposal PDF and record it with the evidence panel on the Verify step, or ask the applicant. Then verify it."
          : "Verify it, or record it from the PDF with the evidence panel on the Verify step.",
      };
    },
  },
  {
    test: /exact-version source page/i,
    build: () => ({ owner: "Officer", title: "A verified fact has no source page", whatToDo: "Make sure every verified fact points to a page of the proposal PDF." }),
  },
  {
    test: /verified fact snapshot|verified snapshot|Verified facts are unavailable|no publishable verified facts/i,
    build: () => ({ owner: "Officer", title: "Verified facts are not saved yet", whatToDo: "Finish verifying the facts and save them as the verified snapshot." }),
  },
  {
    test: /Requirements not configured/i,
    build: () => ({ owner: "C3", title: "Completeness requirements are not set up", whatToDo: "The C3 administrator must configure the requirement set before this check can run." }),
  },
  {
    test: /completeness/i,
    build: () => ({ owner: "Officer", title: "Completeness check is missing or out of date", whatToDo: "Run the completeness checks on the previous step and confirm the result." }),
  },
  // The four inputs C3 itself reports (CaseScreeningService.cs and UnavailableScreeningEvidenceProvider). Each had no rule and showed
  // as "Another input is missing". The server's own sentence is still shown under each title.
  {
    test: /current, complete supporting-document assessment/i,
    build: () => ({
      owner: "C3",
      title: "Supporting-document assessment is missing or not complete",
      whatToDo: "The supporting documents must be assessed as complete for the current proposal before screening can run. Run the supporting-document check on the completeness step.",
    }),
  },
  {
    test: /complaint\/objection, occupation, dispute/i,
    build: () => ({
      owner: "C3",
      title: "Complaint, occupation and dispute evidence is not available",
      whatToDo: "No source-backed record of complaints, occupation, disputes or inheritance is connected yet. An unknown answer cannot be sent to C4 as \"none\".",
    }),
  },
  {
    test: /concurrent-application and adjacent-lease coverage/i,
    build: () => ({
      owner: "C3",
      title: "Concurrent-application and adjacent-lease coverage is not available",
      whatToDo: "No authoritative list of other applications and neighbouring leases is connected. An empty result is not proof that there is no conflict.",
    }),
  },
  {
    test: /parcel-overlap clearance/i,
    build: () => ({
      owner: "C3",
      title: "Parcel-overlap clearance is not established",
      whatToDo: "The C1 parcel data available today cannot confirm that this land does not overlap another parcel. A trusted overlap check is needed.",
    }),
  },
  {
    test: /case-to-parcel association/i,
    build: () => ({
      owner: "C1",
      title: "No trusted link between this case and a parcel",
      whatToDo: "C1 must provide an authoritative link between this application and its land parcel. Choosing a parcel in the browser is not proof.",
    }),
  },
  {
    test: /C1 parcel ID|Select the actual C1/i,
    build: () => ({ owner: "C1", title: "No C1 parcel selected", whatToDo: "A C1 parcel must be linked to this application. The location text in the proposal is not a parcel identifier." }),
  },
  {
    test: /C1 parcel/i,
    build: () => ({ owner: "C1", title: "C1 parcel data could not be read", whatToDo: "The C1 service did not return usable parcel data. C1 must make it available, then run screening again." }),
  },
  {
    test: /governance\/spatial review evidence/i,
    build: () => ({ owner: "C4", title: "Governance and spatial evidence is not connected", whatToDo: "C4 must connect a versioned evidence source for conflict and occupation checks." }),
  },
  {
    test: /catalogue|manifest/i,
    build: () => ({ owner: "C4", title: "C4 regulatory catalogue is not approved", whatToDo: "C4 must approve and activate a catalogue version before regulatory screening can run." }),
  },
  {
    test: /C4 input contract is incomplete/i,
    build: () => ({ owner: "C4", title: "C4 could not accept the screening input", whatToDo: "See the detail below. C4 and C3 owners need to resolve it together." }),
  },
];

export function describeMissingInput(original: string): DescribedMissingInput {
  const text = (original ?? "").trim();
  for (const rule of rules) {
    const match = text.match(rule.test);
    if (match) return { ...rule.build(match, text), original: text };
  }
  return { owner: "C3", title: "Another input is missing", whatToDo: "See the detail below.", original: text };
}

export type MissingInputGroup = { owner: MissingInputOwner; label: string; items: DescribedMissingInput[] };

/** Groups the server's list by who must supply each input, officer items first. Order inside a group is kept. */
export function groupMissingInputs(missingInputs: readonly string[] | null | undefined): MissingInputGroup[] {
  const described = (missingInputs ?? []).filter((text) => (text ?? "").trim().length > 0).map(describeMissingInput);
  return missingInputOwnerOrder
    .map((owner) => ({ owner, label: missingInputOwnerLabels[owner], items: described.filter((item) => item.owner === owner) }))
    .filter((group) => group.items.length > 0);
}
