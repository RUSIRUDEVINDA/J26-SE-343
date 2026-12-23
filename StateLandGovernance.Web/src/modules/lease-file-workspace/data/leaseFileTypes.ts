import type {
  ClearanceSnapshots,
  ProcedureStageId,
} from "./leaseProcedure";

export type LeaseFilePurpose =
  | "Residential"
  | "Commercial"
  | "Agricultural"
  | "Other";

export type LeaseFileRecord = {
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

export type CreateLeaseFileInput = {
  id?: string;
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
  requiresMinisterApproval: boolean;
  kachcharyQualified?: boolean;
};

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

export function emptyLeaseFileRecord(id: string): LeaseFileRecord {
  return {
    id,
    name: "",
    leadFileNo: "",
    district: "",
    divisionalSecretariat: "",
    gnDivision: "",
    idNo: "",
    dsFileNo: "",
    dsFileYear: "",
    provFileNo: "",
    provFileYear: "",
    leadFileNoDetail: "",
    leadFileYear: "",
    purpose: "Residential",
    procedureStage: "dsIntake",
    clearanceSnapshots: {
      divisionalSecretariat: [],
      provincialLandCommissioner: [],
      landCommissionerGeneral: [],
      otherAgencies: [],
    },
  };
}