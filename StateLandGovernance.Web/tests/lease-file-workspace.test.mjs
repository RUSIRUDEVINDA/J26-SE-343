import assert from "node:assert/strict";
import test from "node:test";

const {
  LEASE_PROCEDURE_STAGES,
  getChecklistForPurpose,
  getVisibleProcedureStages,
} = await import(
  "../src/modules/lease-file-workspace/data/leaseProcedure.ts"
);

test("residential checklist includes core DS intake documents", () => {
  const items = getChecklistForPurpose("Residential");
  const labels = items.map((i) => i.id);
  assert.ok(labels.includes("request-letter"));
  assert.ok(labels.includes("appendix-17"));
  assert.ok(labels.includes("gn-certificate"));
  assert.ok(labels.includes("reg-197-note"));
});

test("agricultural checklist includes appendix 18/19 and status report", () => {
  const items = getChecklistForPurpose("Agricultural");
  const labels = items.map((i) => i.id);
  assert.ok(labels.includes("appendix-18-19"));
  assert.ok(labels.includes("status-report"));
  assert.ok(labels.includes("reg-198-note"));
  assert.equal(labels.includes("reg-197-note"), false);
});

test("minister stage hidden unless requiresMinisterApproval", () => {
  const without = getVisibleProcedureStages({
    purpose: "Commercial",
    requiresMinisterApproval: false,
  });
  const withMinister = getVisibleProcedureStages({
    purpose: "Commercial",
    requiresMinisterApproval: true,
  });
  assert.equal(
    without.some((s) => s.id === "ministerApproval"),
    false,
  );
  assert.equal(
    withMinister.some((s) => s.id === "ministerApproval"),
    true,
  );
});

test("kachchary qualification stage only for residential", () => {
  const residential = getVisibleProcedureStages({
    purpose: "Residential",
    requiresMinisterApproval: false,
  });
  const commercial = getVisibleProcedureStages({
    purpose: "Commercial",
    requiresMinisterApproval: false,
  });
  assert.ok(residential.some((s) => s.id === "qualification"));
  assert.equal(commercial.some((s) => s.id === "qualification"), false);
});

test("procedure stage order is stable", () => {
  const ids = LEASE_PROCEDURE_STAGES.map((s) => s.id);
  assert.deepEqual(ids, [
    "dsIntake",
    "qualification",
    "dsVerification",
    "lineAgencyConsents",
    "dsRecommendation",
    "districtSecretariat",
    "provincialLandCommissioner",
    "lcgdApproval",
    "ministerApproval",
    "leaseInstrumentIssued",
  ]);
});