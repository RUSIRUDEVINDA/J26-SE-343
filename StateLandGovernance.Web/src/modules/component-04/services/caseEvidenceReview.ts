export const answerKeys = ["legalDispute", "unauthorizedOccupation", "objection", "familyOrInheritanceClaim", "priorActivity"] as const;
export const listKeys = ["complaints", "adjacentLeases", "spatialConstraints"] as const;
export type AnswerKey = (typeof answerKeys)[number];
export type ListKey = (typeof listKeys)[number];
type Item = Record<string, string>;

export interface EvidenceForm {
  answers: Record<AnswerKey, { value: "" | "yes" | "no"; source: string }>;
  lists: Record<ListKey, { checked: boolean; source: string; items: Item[] }>;
}

export type ReviewInput = { expectedRevision: number }
  & Record<AnswerKey, { value: boolean | null; source: string | null }>
  & Record<ListKey, { checked: boolean; source: string | null; items: Record<string, unknown>[] | null }>;

export interface ParcelLinkState {
  active: { parcelId: string; confirmedByActorId: string; confirmedAtUtc: string } | null;
}

/** The review path exists only for the confirmed parcel. No link means nothing can be loaded or saved. */
export function reviewPath(caseId: string, link: ParcelLinkState | null): string | null {
  return link?.active ? `/api/governance-intelligence/cases/${caseId}/parcels/${link.active.parcelId}/evidence-review` : null;
}

const numeric = new Set(["proximityDistanceMeters"]);

export function emptyForm(): EvidenceForm {
  return {
    answers: Object.fromEntries(answerKeys.map(key => [key, { value: "", source: "" }])) as EvidenceForm["answers"],
    lists: Object.fromEntries(listKeys.map(key => [key, { checked: false, source: "", items: [] }])) as unknown as EvidenceForm["lists"],
  };
}

/** An unanswered question is sent as null, never as false. */
export function buildInput(form: EvidenceForm, expectedRevision: number): ReviewInput {
  const answers = answerKeys.map(key => {
    const { value, source } = form.answers[key];
    return [key, { value: value === "" ? null : value === "yes", source: value === "" ? null : source.trim() }];
  });
  const lists = listKeys.map(key => {
    const { checked, source, items } = form.lists[key];
    return [key, {
      checked,
      source: checked ? source.trim() : null,
      items: checked ? items.map(item => toEntry(key, item)) : [],
    }];
  });
  return { expectedRevision, ...Object.fromEntries([...answers, ...lists]) } as ReviewInput;
}

function toEntry(key: ListKey, item: Item): Record<string, unknown> {
  const entry: Record<string, unknown> = {};
  for (const [name, value] of Object.entries(item)) entry[name] = numeric.has(name) ? Number(value) : value;
  if (key === "complaints") entry.receivedAtUtc = item.receivedAtUtc ? `${item.receivedAtUtc.slice(0, 10)}T00:00:00Z` : undefined;
  if (key === "spatialConstraints") entry.isBufferZone ??= false;
  return entry;
}

export function fromInput(input: ReviewInput): EvidenceForm {
  const form = emptyForm();
  for (const key of answerKeys) {
    const { value, source } = input[key];
    form.answers[key] = { value: value === null ? "" : value ? "yes" : "no", source: source ?? "" };
  }
  for (const key of listKeys) {
    const { checked, source, items } = input[key];
    form.lists[key] = {
      checked,
      source: source ?? "",
      items: (items ?? []).map(entry => Object.fromEntries(Object.entries(entry)
        .filter(([, value]) => value !== null)
        .map(([name, value]) => [name, name === "receivedAtUtc" ? String(value).slice(0, 10) : String(value)]))),
    };
    if (key === "spatialConstraints") form.lists[key].items.forEach(item => delete item.isBufferZone);
  }
  return form;
}
