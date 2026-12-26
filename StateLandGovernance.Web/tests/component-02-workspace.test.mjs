import test from "node:test";
import assert from "node:assert/strict";
import { readSavedWorkspace, toSavedWorkspace, workspaceId } from "../src/modules/component-02/utils/workspace.ts";

const state = { confirmed: true, assessment: { grade: "A" }, draft: "Draft text", fields: { income: "200000" } };
const document = { kind: "bank", fileName: "bank.pdf", ocrProvider: "azure", pagesRead: 6, totalPages: 6, isComplete: true,
  fields: { income: "200000" }, text: "PRIVATE OCR TEXT", tables: [[["PRIVATE CELL"]]] };

test("saved work round-trips without original document contents", () => {
  const json = JSON.stringify(toSavedWorkspace(state, [document], true));
  assert.doesNotMatch(json, /PRIVATE/);
  const restored = readSavedWorkspace(JSON.parse(json));
  assert.equal(restored.draft, "Draft text");
  assert.equal(restored.assessment.grade, "A");
  assert.equal(restored.documents[0].fileName, "bank.pdf");
});
test("unfinished extraction is not saved as confirmed or complete", () => {
  const saved = toSavedWorkspace(state, [document], false);
  assert.deepEqual([saved.confirmed, saved.assessment, saved.documents], [false, null, []]);
  assert.equal(saved.draft, "Draft text");
});
test("nothing saved is different from an unreadable save", () => {
  assert.equal(readSavedWorkspace(undefined), null);
  assert.throws(() => readSavedWorkspace({ version: 99 }), /cannot read/);
});
test("the browser reuses one workspace ID", () => {
  const values = new Map();
  const storage = { getItem: key => values.get(key) ?? null, setItem: (key, value) => values.set(key, value) };
  assert.equal(workspaceId(storage, () => "one"), "one");
  assert.equal(workspaceId(storage, () => "two"), "one");
});
