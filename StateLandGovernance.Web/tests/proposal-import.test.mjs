import assert from "node:assert/strict";
import test from "node:test";
import fs from "node:fs";
import { parseProposalImport } from "../src/modules/component-02/utils/proposalImport.ts";

const template = fs.readFileSync("../StateLandGovernance/src/Modules/LeaseFeasibility/Application/Proposals/LandDepartmentProposalTemplate.cs", "utf8");
const keys = [...template.matchAll(/new\("(\w+)", "/g)].map(match => match[1]);
const files = ["vegetable-nursery", "spice-processing", "mushroom-farm"];
const sample = () => JSON.parse(fs.readFileSync(`public/proposal-samples/${files[0]}.json`, "utf8"));

test("pass/fail fixtures distinguish upload rejection from completion and financial review", () => {
  const read = name => fs.readFileSync(`public/proposal-samples/${name}.json`, "utf8");
  const pass = parseProposalImport(read("pass-complete"), keys).input;
  assert.equal(Object.values(pass.facts).filter(Boolean).length, 49);
  assert.equal(Number(pass.budget.initialInvestment) - Number(pass.budget.ownFunding), 0);
  const incomplete = parseProposalImport(read("fail-missing-answers"), keys).input;
  assert.equal(Object.values(incomplete.facts).filter(value => !value).length, 5);
  assert.throws(() => parseProposalImport(read("fail-invalid-budget"), keys), /budget.monthlySales/);
  const loss = parseProposalImport(read("fail-financial-review"), keys).input.budget;
  assert.equal(Number(loss.monthlySales) - Number(loss.monthlyProductionCosts) - Number(loss.monthlyOperatingCosts), -200000);
  assert.equal(Number(loss.initialInvestment) - Number(loss.ownFunding), 2300000);
});

test("all three examples cover every current Department answer and import without enabling AI", () => {
  assert.equal(keys.length, 49);
  for (const name of files) {
    const data = JSON.parse(fs.readFileSync(`public/proposal-samples/${name}.json`, "utf8"));
    const result = parseProposalImport(JSON.stringify({ ...data, useAi: true }), keys);
    assert.deepEqual(Object.keys(result.input.facts).sort(), [...keys].sort());
    assert.ok(Object.values(result.input.facts).every(value => value.length > 0));
    assert.equal(result.input.useAi, false);
    assert.match(result.sampleNotice, /SYNTHETIC/);
    assert.equal(result.input.budget.monthlySales, String(data.budget.monthlySales));
  }
});

test("rejects malformed, oversized, unsupported and unsafe input", () => {
  assert.throws(() => parseProposalImport("{", keys), /valid JSON/);
  assert.throws(() => parseProposalImport(" ".repeat(250001), keys), /250 KB/);
  for (const change of [
    { schemaVersion: 2 }, { applicationId: "" }, { purpose: "x".repeat(2001) },
    { language: "xx" }, { reviewedFinancials: { confirmed: true } }, { facts: { unexpected: "test" } },
    { facts: { applicantName: {} } }, { facts: { applicantName: "x".repeat(4001) } },
    { budget: { monthlySales: -1 } }, { budget: { monthlySales: true } },
    { budget: { monthlySales: "Infinity" } }, { budget: { monthlySales: 1e13 } },
    { budget: { surprise: 12 } }, { budget: [] },
  ]) assert.throws(() => parseProposalImport(JSON.stringify({ ...sample(), ...change }), keys));
});

test("preserves unknown amounts and supports incomplete answers for review", () => {
  const parsed = parseProposalImport(JSON.stringify({ ...sample(), facts: {}, budget: { monthlySales: null, ownFunding: "0" } }), keys);
  assert.deepEqual(parsed.input.facts, {});
  assert.equal(parsed.input.budget.monthlySales, "");
  assert.equal(parsed.input.budget.ownFunding, "0");
});
