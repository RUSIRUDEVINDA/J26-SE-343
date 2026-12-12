import type { LeaseFilePurpose } from "./mockLeaseFiles";

export type ProcedureStageId =
  | "dsIntake"
  | "qualification"
  | "dsVerification"
  | "lineAgencyConsents"
  | "dsRecommendation"
  | "districtSecretariat"
  | "provincialLandCommissioner"
  | "lcgdApproval"
  | "ministerApproval"
  | "leaseInstrumentIssued";

export type ProcedureStage = {
  id: ProcedureStageId;
  label: string;
  description: string;
  residentialOnly?: boolean;
  conditionalMinister?: boolean;
};

export const LEASE_PROCEDURE_STAGES: ProcedureStage[] = [
  {
    id: "dsIntake",
    label: "DS intake",
    description:
      "Request letter and PLC Form 01 received at the Divisional Secretariat.",
  },
  {
    id: "qualification",
    label: "Land Kachchary qualification",
    description:
      "Residential applicants qualify through Land Kachchary selection where applicable.",
    residentialOnly: true,
  },
  {
    id: "dsVerification",
    label: "DS verification",
    description:
      "Confirm state land availability, field inspection, and GN report.",
  },
  {
    id: "lineAgencyConsents",
    label: "Line agency consents",
    description:
      "Urban Council / Pradeshiya Sabha and other line agencies as required.",
  },
  {
    id: "dsRecommendation",
    label: "DS recommendation",
    description: "Divisional Secretary recommendation on the lease file.",
  },
  {
    id: "districtSecretariat",
    label: "District Secretariat",
    description: "File forwarded through the District Secretariat.",
  },
  {
    id: "provincialLandCommissioner",
    label: "Provincial Land Commissioner",
    description: "Preliminary approval and recommendation to LCGD.",
  },
  {
    id: "lcgdApproval",
    label: "Land Commissioner General",
    description: "Land Commissioner General approval for long-term lease.",
  },
  {
    id: "ministerApproval",
    label: "Hon. Minister approval",
    description:
      "Required for larger extents or where Section 6 / ministry circular applies.",
    conditionalMinister: true,
  },
  {
    id: "leaseInstrumentIssued",
    label: "Lease instrument issued",
    description: "Lease approval or instrument returned to DS for notification.",
  },
];

export type ChecklistItem = {
  id: string;
  label: string;
  essential?: boolean;
  optional?: boolean;
};

const CORE_INTAKE_ITEMS: ChecklistItem[] = [
  {
    id: "request-letter",
    label: "Request letter to the Divisional Secretary",
    essential: true,
  },
  {
    id: "plc-form-01",
    label: "PLC Form 01 — application for state land on lease",
    essential: true,
  },
  {
    id: "appendix-17",
    label: "Appendix 17 affidavit (Land Reg. 207.2 IX)",
    essential: true,
  },
  {
    id: "tax-affidavit-2009-5",
    label: "Tax-payment affidavit (CG circular 2009/5)",
    essential: true,
  },
  {
    id: "nic-copy",
    label: "NIC of applicant",
    essential: true,
  },
  {
    id: "gn-certificate",
    label: "GN certificate (residence / applicant details)",
    essential: true,
  },
  {
    id: "plan-sketch",
    label: "Plan or sketch of the requested land",
    essential: true,
  },
  {
    id: "institutional-consent",
    label: "Consent of related institution / department (if applicable)",
    optional: true,
  },
  {
    id: "uc-ps-concurrence",
    label: "Urban Council / Pradeshiya Sabha concurrence (if in UC/PS area)",
    optional: true,
  },
];

const RESIDENTIAL_ITEMS: ChecklistItem[] = [
  {
    id: "reg-197-note",
    label: "Eligibility under Land Reg. 197 (residential long-term lease)",
    essential: true,
  },
  {
    id: "circular-2008-04",
    label: "Qualification per CG circular 2008/04 (where applicable)",
    essential: true,
  },
];

const AGRI_COMMERCIAL_ITEMS: ChecklistItem[] = [
  {
    id: "reg-198-note",
    label: "Eligibility under Land Reg. 198 (agricultural / commercial)",
    essential: true,
  },
  {
    id: "status-report",
    label: "Status report on development of the land",
    essential: true,
  },
  {
    id: "appendix-18-19",
    label: "Appendix 18 or Appendix 19 report (Land Ordinance 199.2 (d))",
    essential: true,
  },
];

export const SUPPORTING_CERTIFICATE_ITEMS: ChecklistItem[] = [
  { id: "birth", label: "Birth certificate (heirs / succession)", optional: true },
  {
    id: "marriage",
    label: "Marriage certificate (heirs / succession)",
    optional: true,
  },
  {
    id: "death",
    label: "Death certificate (heirs / succession)",
    optional: true,
  },
  {
    id: "residence",
    label: "Residence certificate (supplementary)",
    optional: true,
  },
];

export const CHECKLIST_SECTION_TITLES = {
  intake: "Intake documents (DS checklist)",
  supporting: "Supporting certificates (when applicable)",
} as const;

export type LocationTabId = "documents" | "district" | "ds" | "gn";

export const LOCATION_TABS: { id: LocationTabId; label: string }[] = [
  { id: "documents", label: "Intake complete" },
  { id: "district", label: "District" },
  { id: "ds", label: "Divisional Secretariat" },
  { id: "gn", label: "GN division" },
];

export function getLegalBasisLabel(purpose: LeaseFilePurpose): string {
  switch (purpose) {
    case "Residential":
      return "Residential long-term lease — Land Reg. 197; CG circular 2008/04";
    case "Agricultural":
      return "Agricultural long-term lease — Land Reg. 198";
    case "Commercial":
      return "Commercial long-term lease — Land Reg. 198";
    default:
      return "Long-term state land lease — verify purpose-specific regulations";
  }
}

export function getChecklistForPurpose(purpose: LeaseFilePurpose): ChecklistItem[] {
  const items = [...CORE_INTAKE_ITEMS];
  if (purpose === "Residential") {
    items.push(...RESIDENTIAL_ITEMS);
  } else if (purpose === "Agricultural" || purpose === "Commercial") {
    items.push(...AGRI_COMMERCIAL_ITEMS);
  }
  return items;
}

export function getProcedureStageLabel(stageId: ProcedureStageId): string {
  return (
    LEASE_PROCEDURE_STAGES.find((s) => s.id === stageId)?.label ?? stageId
  );
}

export function getVisibleProcedureStages(options: {
  purpose: LeaseFilePurpose;
  requiresMinisterApproval?: boolean;
}): ProcedureStage[] {
  return LEASE_PROCEDURE_STAGES.filter((stage) => {
    if (stage.residentialOnly && options.purpose !== "Residential") {
      return false;
    }
    if (stage.conditionalMinister && !options.requiresMinisterApproval) {
      return false;
    }
    return true;
  });
}

export function getProcedureStageIndex(
  stageId: ProcedureStageId,
  visibleStages: ProcedureStage[],
): number {
  return visibleStages.findIndex((s) => s.id === stageId);
}

export type AgencyClearanceRow = {
  id: string;
  reference: string;
  summary: string;
};

export type ClearanceSnapshots = {
  divisionalSecretariat: AgencyClearanceRow[];
  provincialLandCommissioner: AgencyClearanceRow[];
  landCommissionerGeneral: AgencyClearanceRow[];
  otherAgencies: AgencyClearanceRow[];
};

export const LINE_AGENCY_TEMPLATES: AgencyClearanceRow[] = [
  {
    id: "uc-ps",
    reference: "UC/PS/CONC",
    summary: "Urban Council / Pradeshiya Sabha concurrence",
  },
  {
    id: "cea",
    reference: "CEA/CLEAR",
    summary: "Central Environmental Authority clearance",
  },
  {
    id: "coast",
    reference: "CCD/CLEAR",
    summary: "Coast Conservation Department (if coastal)",
  },
  {
    id: "archaeology",
    reference: "ARCH/CLEAR",
    summary: "Department of Archaeology (if applicable)",
  },
  {
    id: "uda",
    reference: "UDA/CONC",
    summary: "Urban Development Authority concurrence (if applicable)",
  },
  {
    id: "survey",
    reference: "SUR/VAL",
    summary: "Survey identification / valuation letter",
  },
];