export interface ConsolidatedAssessment {
  assessmentId: string;
  caseId: string;
  applicationReference: string;
  proposalVersion: string;
  verifiedFactSnapshotId: string;
  evaluatedAtUtc: string;
  overallStatus: string;
  officerRecommendationSummary: string;
  requiredConditions: string[];
  consolidatedFindings: { dimension: string; itemName: string; status: string; details: string;
    evidenceReference?: string; sourceAuthorityOrRule?: string; requiresHumanReview: boolean; isBlocking: boolean }[];
  regulatoryCheck: Record<string, unknown>;
  conflictCheck: Record<string, unknown>;
  earlyGovernanceCheck: Record<string, unknown>;
  provenance: Record<string, unknown>;
}
export type ScreeningDecisionKind = "Cleared" | "NeedsMoreInformation" | "CommissionerReview";
export interface ScreeningDecision {
  kind: ScreeningDecisionKind;
  assessmentId: string;
  reasonCode?: string | null;
  reason: string;
  /** Recorded for the Commissioner. They are notes and are never applied automatically. */
  conditions: string[];
  missingRuleInputs: string[];
  ruleCodes: string[];
  /** Items C4 lists but another office confirms (eligibility, allocation route). Shown to the officer; they do not hold the case. */
  confirmedOutsideScreening?: string[] | null;
  /** C4 checks that returned "Clear" only because C3 had no input for them. Shown as "Not assessed", never as satisfied. */
  notAssessed?: string[] | null;
  applicabilityPendingConfirmation: boolean;
}
export interface CaseScreeningState {
  caseId: string;
  caseRevision: number;
  verifiedFactSnapshotId?: string;
  parcelId?: string;
  status: "BlockedIncomplete" | "ReadyForScreening" | "Assessed" | "Stale" | "Pending";
  isCurrent: boolean;
  isDevelopmentSpatialMock?: boolean;
  spatialProvenanceLabel?: string;
  /** True only when an officer has confirmed this parcel for the case. A parcel from the page is only a proposal. */
  parcelConfirmed?: boolean;
  missingInputs: string[];
  /** Plain notes from C3, such as the consistency check and who acknowledged an extent difference. */
  notes?: string[] | null;
  extentAcknowledgementRequired?: boolean;
  /** What C3 decided from the current C4 result. Absent when there is no current result. */
  decision?: ScreeningDecision | null;
  /** "default" normally. Anything else is a demonstration configuration and must be shown as one. */
  applicabilityProfile?: string | null;
  applicabilityLabel?: string | null;
  latestAssessment?: { caseId: string; snapshotId: string; parcelId?: string; inputFingerprint: string;
    policyFingerprint: string; assessment: ConsolidatedAssessment };
}
