import type {
  ClearanceSnapshots,
  ProcedureStageId,
} from "./leaseProcedure";

export type LeaseFilePurpose =
  | "Residential"
  | "Commercial"
  | "Agricultural"
  | "Other";

export type MockLeaseFileRecord = {
  id: string;
  name: string;
  leadFileNo: string;
  district: string;
  divisionalSecretariat: string;
  gnDivision: string;
  idNo: string;
  dsFileNo: string;
  dsFileYear: string;
  provFileNo: string;
  provFileYear: string;
  leadFileNoDetail: string;
  leadFileYear: string;
  purpose: LeaseFilePurpose;
  procedureStage: ProcedureStageId;
  requiresMinisterApproval?: boolean;
  kachcharyQualified?: boolean;
  clearanceSnapshots: ClearanceSnapshots;
  intakeCheckedIds?: string[];
};

export const MOCK_LEASE_FILES: MockLeaseFileRecord[] = [
  {
    id: "LF-2024-001",
    name: "Nimal Perera",
    leadFileNo: "LF/WS/COL/1182",
    district: "Colombo",
    divisionalSecretariat: "Kolonnawa",
    gnDivision: "Wadulla",
    idNo: "199512345678",
    dsFileNo: "DS/44",
    dsFileYear: "2024",
    provFileNo: "PR/210",
    provFileYear: "2024",
    leadFileNoDetail: "LF/1182",
    leadFileYear: "2024",
    purpose: "Residential",
    procedureStage: "lineAgencyConsents",
    kachcharyQualified: true,
    clearanceSnapshots: {
      divisionalSecretariat: [
        {
          id: "ds-1",
          reference: "DS/44/2024",
          summary: "Field verification — state land availability confirmed",
        },
        {
          id: "ds-2",
          reference: "DS/44/2024-A",
          summary: "Intake checklist and plan on file",
        },
      ],
      provincialLandCommissioner: [],
      landCommissionerGeneral: [],
      otherAgencies: [
        {
          id: "ag-ps",
          reference: "PS/KOL/12/2024",
          summary: "Pradeshiya Sabha concurrence",
        },
      ],
    },
    intakeCheckedIds: [
      "request-letter",
      "plc-form-01",
      "appendix-17",
      "tax-affidavit-2009-5",
      "nic-copy",
      "gn-certificate",
      "plan-sketch",
      "reg-197-note",
      "circular-2008-04",
    ],
  },
  {
    id: "LF-2024-002",
    name: "Green Harvest Pvt Ltd",
    leadFileNo: "LF/WS/GAM/0901",
    district: "Gampaha",
    divisionalSecretariat: "Negombo",
    gnDivision: "Kochchikade",
    idNo: "PV00234567",
    dsFileNo: "DS/12",
    dsFileYear: "2023",
    provFileNo: "PR/088",
    provFileYear: "2023",
    leadFileNoDetail: "LF/0901",
    leadFileYear: "2023",
    purpose: "Agricultural",
    procedureStage: "provincialLandCommissioner",
    clearanceSnapshots: {
      divisionalSecretariat: [
        {
          id: "ds-1",
          reference: "DS/12/2023",
          summary: "DS recommendation forwarded to District Secretariat",
        },
      ],
      provincialLandCommissioner: [
        {
          id: "plc-1",
          reference: "PLC/GAM/REC/0901",
          summary: "Preliminary approval — recommend to LCGD",
        },
      ],
      landCommissionerGeneral: [],
      otherAgencies: [
        {
          id: "ag-cea",
          reference: "CEA/CLEAR/88",
          summary: "Environmental clearance",
        },
        {
          id: "ag-survey",
          reference: "SUR/VAL/901",
          summary: "Survey identification completed",
        },
      ],
    },
    intakeCheckedIds: [
      "request-letter",
      "plc-form-01",
      "appendix-17",
      "appendix-18-19",
      "status-report",
      "reg-198-note",
      "plan-sketch",
    ],
  },
  {
    id: "LF-2025-003",
    name: "City Retail Holdings",
    leadFileNo: "LF/WS/COL/2204",
    district: "Colombo",
    divisionalSecretariat: "Thimbirigasyaya",
    gnDivision: "Kotikawatta",
    idNo: "PV00998877",
    dsFileNo: "DS/07",
    dsFileYear: "2025",
    provFileNo: "PR/301",
    provFileYear: "2025",
    leadFileNoDetail: "LF/2204",
    leadFileYear: "2025",
    purpose: "Commercial",
    procedureStage: "ministerApproval",
    requiresMinisterApproval: true,
    clearanceSnapshots: {
      divisionalSecretariat: [
        {
          id: "ds-1",
          reference: "DS/07/2025",
          summary: "DS recommendation — extent exceeds 5 acres",
        },
      ],
      provincialLandCommissioner: [
        {
          id: "plc-1",
          reference: "PLC/COL/REC/2204",
          summary: "Recommendation to LCGD with ministry route",
        },
      ],
      landCommissionerGeneral: [
        {
          id: "lcgd-1",
          reference: "LCGD/APP/2204",
          summary: "LCGD approval — referred for Minister concurrence",
        },
      ],
      otherAgencies: [
        {
          id: "ag-uda",
          reference: "UDA/CONC/2204",
          summary: "UDA concurrence for commercial use",
        },
        {
          id: "ag-cea",
          reference: "CEA/CLEAR/2204",
          summary: "Environmental clearance",
        },
      ],
    },
    intakeCheckedIds: [
      "request-letter",
      "plc-form-01",
      "appendix-17",
      "appendix-18-19",
      "status-report",
      "reg-198-note",
      "tax-affidavit-2009-5",
      "institutional-consent",
    ],
  },
  {
    id: "LF-2024-004",
    name: "Ayesha Fernando",
    leadFileNo: "LF/WS/KAL/0333",
    district: "Kalutara",
    divisionalSecretariat: "Panadura",
    gnDivision: "Kochchikade",
    idNo: "198876543210",
    dsFileNo: "DS/19",
    dsFileYear: "2024",
    provFileNo: "PR/144",
    provFileYear: "2024",
    leadFileNoDetail: "LF/0333",
    leadFileYear: "2024",
    purpose: "Residential",
    procedureStage: "dsIntake",
    kachcharyQualified: false,
    clearanceSnapshots: {
      divisionalSecretariat: [
        {
          id: "ds-1",
          reference: "DS/19/2024",
          summary: "Application registered — pending completeness review",
        },
      ],
      provincialLandCommissioner: [],
      landCommissionerGeneral: [],
      otherAgencies: [],
    },
    intakeCheckedIds: ["request-letter", "plc-form-01"],
  },
];

export const DISTRICT_OPTIONS = [
  "Colombo",
  "Gampaha",
  "Kalutara",
  "Kandy",
  "Matale",
] as const;

export const DS_OPTIONS: Record<string, string[]> = {
  Colombo: ["Kolonnawa", "Thimbirigasyaya", "Colombo"],
  Gampaha: ["Negombo", "Gampaha", "Ja-Ela"],
  Kalutara: ["Panadura", "Kalutara", "Horana"],
  Kandy: ["Kandy", "Gampola"],
  Matale: ["Matale", "Dambulla"],
};

export const LEASE_FILE_PURPOSES: LeaseFilePurpose[] = [
  "Residential",
  "Commercial",
  "Agricultural",
  "Other",
];

export function getLeaseFileById(id: string): MockLeaseFileRecord | undefined {
  return MOCK_LEASE_FILES.find((row) => row.id === id);
}