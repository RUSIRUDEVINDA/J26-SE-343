export type ProposalPresetKey = "proposal-1" | "proposal-2" | "proposal-3";

export interface ProposalPresetMeta {
  key: ProposalPresetKey;
  shortLabel: string;
  title: string;
  caseId: string;
  anomalyCaseId: string;
  summary: string;
  auditRecordId: string;
}

export const PROPOSAL_PRESETS: Record<ProposalPresetKey, ProposalPresetMeta> = {
  "proposal-1": {
    key: "proposal-1",
    shortLabel: "Proposal 1 · Clean Lease (PP1-FINAL-CLEAR-001)",
    title: "Proposal 1 — Standard Clean Lease (No Escalation)",
    caseId: "PP1-FINAL-CLEAR-001",
    anomalyCaseId: "PP1-ANOMALY-COMMISSIONER-001",
    summary: "Legacy synthetic proposal input preset. Outcomes, anomaly scores and audit status must be retrieved from actual backend evaluations; none is promised by this selection.",
    auditRecordId: "083d4e8b-6a13-4791-8d65-e05b4f3515ea",
  },
  "proposal-2": {
    key: "proposal-2",
    shortLabel: "Proposal 2 · Early Referral (PP1-FINAL-REFERRAL-001)",
    title: "Proposal 2 — Boundary / Legal Dispute Referred Early",
    caseId: "PP1-FINAL-REFERRAL-001",
    anomalyCaseId: "PP1-FINAL-DELAYED-001",
    summary: "Legacy synthetic boundary-dispute input preset. Supplied concerns require review; referral or assessment status is known only from the backend.",
    auditRecordId: "083d4e8b-6a13-4791-8d65-e05b4f3515ea",
  },
  "proposal-3": {
    key: "proposal-3",
    shortLabel: "Proposal 3 · Full Escalation (PP1-FINAL-COMBINED-001)",
    title: "Proposal 3 — Complex Escalated Lease (Full Component 4 Stack)",
    caseId: "PP1-FINAL-COMBINED-001",
    anomalyCaseId: "PP1-FINAL-COMBINED-001",
    summary: "Legacy synthetic concern/complaint input preset. This description supplies no classifier probability, anomaly score, ledger transaction or clearance result.",
    auditRecordId: "083d4e8b-6a13-4791-8d65-e05b4f3515ea",
  },
};

export const PROPOSAL_PRESET_LIST: ProposalPresetMeta[] = [
  PROPOSAL_PRESETS["proposal-1"],
  PROPOSAL_PRESETS["proposal-2"],
  PROPOSAL_PRESETS["proposal-3"],
];

function createCompleteComplianceInput(proposalId: string) {
  return {
    proposalId,
    location: {
      province: "Southern",
      district: "Hambantota",
      divisionalSecretariatDivision: "Hambantota",
      gramaNiladhariDivision: "Hambantota West",
      description: "State-land lease proposal demonstration parcel.",
    },
    landRequirement: {
      requiresLand: true,
      extentHectares: 2.5,
      landType: "Commercial",
      allocationDetails: "Lease allocation supported by the referenced survey plan.",
      resettlementApplicable: false,
    },
    preliminaryAssessment: {
      preFeasibilityDone: true,
      preFeasibilityRef: "PRE-FEAS-2026-001",
      eiaDone: true,
      eiaRef: "CEA-EIA-2026-001",
      assessmentReportReferences: ["ASSESSMENT-2026-001"],
    },
    policyAlignment: {
      declaredPolicies: ["National Physical Planning Policy"],
      alignmentExplanation: "The proposed use follows the declared regional development policy.",
    },
    stakeholders: {
      expectedStakeholders: ["DS-HAMBANTOTA", "CEA", "SURVEY-DEPT"],
      consultedStakeholders: ["DS-HAMBANTOTA", "CEA", "SURVEY-DEPT"],
      duplicationAssessmentSupplied: true,
      overlapMitigationRef: "OVERLAP-2026-001",
    },
    resultFramework: {
      nodes: [{ nodeId: "OUT-1", nodeType: "Impact", title: "Lease site operational", parentNodeId: null as string | null, kpiReferences: ["KPI-1"] }],
    },
    impactAssessment: { impactAssessmentApplicable: false, negativeImpacts: [] },
    riskFramework: {
      risks: [{ riskId: "RISK-1", description: "Construction delay", mitigationStrategy: "Milestone monitoring", isAssumption: false }],
    },
    disasterRiskAssessment: {
      applicable: false,
      assessmentCompleted: false,
      assessmentReference: null,
      hazardsConsidered: [],
      mitigationMeasures: [],
      responsibleRole: "District Planning Officer",
      remarks: "No material disaster-risk exposure identified during screening.",
    },
    monitoringPlan: {
      kpis: [{
        kpiId: "KPI-1",
        outputOrOutcomeRef: "OUT-1",
        unitOfMeasure: "Percent complete",
        baselineValue: 0,
        baselineYear: 2026,
        targetValue: 100,
        meansOfVerification: "Site inspection",
        dataSource: "District monitoring register",
        responsibleRole: "Land Officer",
      }],
    },
    budget: {
      submittedProjectBudget: 100000,
      costComponents: [{ componentId: "COST-1", name: "Capital works", amount: 100000 }],
    },
    financing: {
      financingSources: [{ sourceId: "FUND-1", name: "Applicant equity", amount: 100000 }],
      revenueExpected: false,
      revenueForecastAmount: null,
    },
    socialSafeguard: {
      resettlementApplicable: false,
      resettlementCost: null,
      genderConsidered: true,
      accessibilityConsidered: true,
    },
    implementation: {
      activities: [{ activityId: "ACT-1", name: "Site development", responsibleRole: "Project Manager" }],
      oAndMArrangement: "Annual preventive-maintenance plan",
      oAndMCost: 5000,
      oAndMFundingSource: "Operating revenue",
    },
    economicAppraisal: {
      selectedMethod: "NPV",
      discountRate: 0.1,
      cashFlows: [-100000, 30000, 40000, 50000],
      cashFlowPeriod: "Annual",
      submittedNpv: null,
      submittedIrr: null,
      submittedPaybackPeriod: null,
      submittedCbr: null,
      submittedPvBenefits: null,
      submittedPvCosts: null,
      cbrConvention: "BenefitsOverCosts",
    },
    evidenceReferences: [{ evidenceId: "EVID-1", referenceNumber: "REF-2026-001", verificationStatus: "Verified" }],
  };
}

export function getComplianceEvaluationPreset(presetKey: ProposalPresetKey): {
  actionName: string;
  caseId: string;
  inputJson: string;
} {
  const meta = PROPOSAL_PRESETS[presetKey];
  const input = createCompleteComplianceInput(meta.caseId);

  if (presetKey === "proposal-2") {
    input.location.gramaNiladhariDivision = "";
    input.landRequirement.allocationDetails = "";
    input.preliminaryAssessment.eiaRef = "";
    input.stakeholders.consultedStakeholders = ["DS-HAMBANTOTA", "CEA"];
    input.economicAppraisal.selectedMethod = "";
  } else if (presetKey === "proposal-3") {
    input.landRequirement.requiresLand = false;
    input.landRequirement.extentHectares = 7.5;
    input.budget.submittedProjectBudget = 200000;
    input.financing.financingSources[0].amount = 60000;
    input.financing.revenueExpected = true;
    input.financing.revenueForecastAmount = null;
    input.resultFramework.nodes[0].parentNodeId = "MISSING-PARENT";
    input.resultFramework.nodes[0].nodeType = "Output";
    input.monitoringPlan.kpis[0].unitOfMeasure = "";
    input.implementation.activities[0].responsibleRole = "";
    input.evidenceReferences.push({ evidenceId: "EVID-1", referenceNumber: "REF-DUPLICATE", verificationStatus: "Verified" });
  }

  return {
    actionName: `${meta.caseId} NPD regulatory compliance evaluation`,
    caseId: meta.caseId,
    inputJson: JSON.stringify(input, null, 2),
  };
}

const INDICATORS = [
  "LegalDispute",
  "UnauthorizedOccupation",
  "UnauthorizedConstruction",
  "FamilyOrInheritanceClaim",
  "MultipleClaimants",
  "UnresolvedObjection",
  "PreviousIllegalLandActivity",
] as const;

export function getScreeningPresetJson(presetKey: ProposalPresetKey): string {
  const meta = PROPOSAL_PRESETS[presetKey];
  const recordedAtUtc = "2026-10-12T10:00:00Z";
  const indicators = INDICATORS.map((indicatorType) => {
    let evidenceState = "VerifiedAbsent";
    if (presetKey === "proposal-2" && indicatorType === "LegalDispute") {
      evidenceState = "VerifiedPresent";
    } else if (
      presetKey === "proposal-3" &&
      (indicatorType === "LegalDispute" || indicatorType === "UnauthorizedOccupation")
    ) {
      evidenceState = "VerifiedPresent";
    }
    return {
      indicatorType,
      evidenceState,
      evidenceReference: `SyntheticPp1Seed:${meta.caseId}:${indicatorType}`,
      recordedAtUtc,
    };
  });

  return JSON.stringify(
    {
      caseId: meta.caseId,
      inputVersion: "pp1-seed-contract-v2",
      indicators,
    },
    null,
    2,
  );
}

export function getComplaintPreset(presetKey: ProposalPresetKey): {
  caseId: string;
  complaintText: string;
} {
  if (presetKey === "proposal-1") {
    return {
      caseId: "PP1-FINAL-CLEAR-001",
      complaintText:
        "The divisional secretariat officer delayed issuing the formal receipt and bypassed the standard register sequence during document intake.",
    };
  }
  if (presetKey === "proposal-2") {
    return {
      caseId: "PP1-FINAL-COMPLAINT-001",
      complaintText:
        "Lease revenue payments were recorded, but an enforcement notice still requests the same amount.",
    };
  }
  return {
    caseId: "PP1-FINAL-COMBINED-001",
    complaintText:
      "Protected land may have been transferred and occupied without authorization while review remains unresolved.",
  };
}

export function getStructuredEvaluationPreset(
  capability: "explain",
  presetKey: ProposalPresetKey,
): { actionName: string; inputJson: string } {
  const meta = PROPOSAL_PRESETS[presetKey];

  // capability === "explain"
  if (presetKey === "proposal-1") {
    return {
      actionName: `${meta.caseId} explainability synthesis`,
      inputJson: JSON.stringify(
        {
          subjectId: meta.caseId,
          complianceEvidence: {
            status: "Compliant",
            violatedRules: [],
            unsatisfiedConditions: [],
          },
          conflictEvidence: {
            conflicts: [],
          },
          riskEvidence: {
            overallScore: 0,
            riskSeverity: "Low",
            requiresHumanReview: false,
            triggeredIndicators: [],
          },
        },
        null,
        2,
      ),
    };
  }

  if (presetKey === "proposal-2") {
    return {
      actionName: `${meta.caseId} referral explainability synthesis`,
      inputJson: JSON.stringify(
        {
          subjectId: meta.caseId,
          complianceEvidence: {
            status: "RequiresReview",
            violatedRules: [
              {
                ruleCode: "SCR-LEGAL-DISPUTE",
                ruleCategory: "EarlyScreening",
                summaryMessage: "Recorded legal dispute requires Commissioner review before normal flow continues.",
              },
            ],
            unsatisfiedConditions: [
              "Resolve competing boundary claim before PLC/DLC recommendation.",
            ],
          },
          conflictEvidence: {
            conflicts: [],
          },
          riskEvidence: {
            overallScore: 45,
            riskSeverity: "Moderate",
            requiresHumanReview: true,
            triggeredIndicators: [
              {
                indicatorCode: "IND-REF-OVERRIDE",
                category: "RepeatedOverrideRisk",
                severity: "Moderate",
                evidenceSummary: "Two overrides recorded while survey boundary verification was pending.",
                triggeredRule: "RULE-RISK-002",
                recommendedAction: "Hold normal workflow and refer dossier to Commissioner review.",
              },
            ],
          },
        },
        null,
        2,
      ),
    };
  }

  return {
    actionName: `${meta.caseId} escalated explainability synthesis`,
    inputJson: JSON.stringify(
      {
        subjectId: meta.caseId,
        complianceEvidence: {
          status: "NonCompliant",
          violatedRules: [
            {
              ruleCode: "NPD-ZONE-01",
              ruleCategory: "EnvironmentalSensitivity",
              summaryMessage: "Parcel overlaps PP1-SENSITIVE-ZONE without environmental buffer clearance.",
            },
          ],
          unsatisfiedConditions: [
            "Obtain CEA sensitive-zone buffer clearance.",
            "Resolve unauthorized occupation complaint.",
          ],
        },
        conflictEvidence: {
          conflicts: [
            {
              conflictType: "LandUseIncompatibility",
              severity: "Critical",
              summaryMessage: "Proposed lease conflicts with protected environmental zone designation.",
              evidenceRuleCode: "RULE-CONF-ENV-01",
              recommendedAction: "Escalate to Commissioner and Ministry of Lands for mandate reconciliation.",
            },
          ],
        },
        riskEvidence: {
          overallScore: 85,
          riskSeverity: "Critical",
          requiresHumanReview: true,
          triggeredIndicators: [
            {
              indicatorCode: "IND-COMB-COMPLAINT",
              category: "ComplaintRiskIndicator",
              severity: "High",
              evidenceSummary: "Verified unauthorized occupation complaint (ML v2 probability 78.30%) combined with workflow correction loop.",
              triggeredRule: "RULE-RISK-005",
              recommendedAction: "Require independent Commissioner review and field audit before any further processing.",
            },
          ],
        },
      },
      null,
      2,
    ),
  };
}

