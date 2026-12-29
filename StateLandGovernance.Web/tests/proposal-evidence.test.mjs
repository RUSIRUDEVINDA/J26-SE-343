import test from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { ProposalWorkbench, ProposalEvidence, initialProposalInput } from "../src/modules/component-02/components/ProposalWorkbench.tsx";

const noop = () => {};
const props = { purpose: "Nursery", setPurpose: noop, input: initialProposalInput, setInput: noop, proposal: null, onGenerated: noop, onInvalidate: noop };
test("proposal form displays carried financial evidence and source references", () => {
  const html = renderToStaticMarkup(createElement(ProposalWorkbench, { ...props, reviewedFinancials: {
    income: 200000, balance: 162918.03, debt: 20000, lease: 20000, consistency: 1, overdrafts: 0,
    grade: "A1", defaultHistory: false, confirmed: true, includeCrib: true,
    documents: [{ fileName: "TEST-BANK.pdf", kind: "bank", pagesRead: 6, totalPages: 6, isComplete: true }],
    fieldSources: { income: "Six salary credits from TEST-BANK.pdf" },
  } }));
  assert.match(html, /Financial evidence carried from your review/);
  assert.match(html, /200,000/);
  assert.match(html, /TEST-BANK.pdf/);
  assert.match(html, /Six salary credits/);
  assert.match(html, /A1/);
  assert.match(html, /Historical average balance does not establish available investment funds/);
});
test("proposal form says credit history was not assessed when CRIB is off", () => {
  const html = renderToStaticMarkup(createElement(ProposalWorkbench, { ...props, reviewedFinancials: {
    income: 200000, balance: 162918.03, debt: 20000, lease: 20000, consistency: 1, overdrafts: 0,
    grade: null, defaultHistory: null, confirmed: true, includeCrib: false, documents: [], fieldSources: {},
  } }));
  assert.match(html, /CRIB not included; credit history was not assessed/);
  assert.doesNotMatch(html, /Original CRIB grade/);
});
test("missing assessment is explicitly shown rather than replaced with sample finances", () => {
  const html = renderToStaticMarkup(createElement(ProposalWorkbench, { ...props, reviewedFinancials: null }));
  assert.match(html, /No confirmed financial assessment/);
  assert.doesNotMatch(html, /Financial evidence carried from your review/);
});
test("review screen retains conflicts even when all proposal answers are present", () => {
  const html = renderToStaticMarkup(createElement(ProposalEvidence, { proposal: {
    generationMode: "source-linked-structured-draft", sections: [], warnings: [],
    consistencyReview: { status: "conflicts-found", snapshot: null, monthlySurplusAfterLease: -220000,
      findings: [{ code: "PROJECT_NO_OPERATING_SURPLUS", severity: "error", message: "Sales do not cover costs." }] },
  } }));
  assert.match(html, /Financial conflicts need attention/);
  assert.match(html, /-220,000/);
  assert.match(html, /Sales do not cover costs/);
});
