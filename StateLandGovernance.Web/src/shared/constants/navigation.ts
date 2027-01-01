import {
  canUseLandIntelligenceApplicantNav,
  canUseLandIntelligenceOfficerNav,
  landIntelligenceHomeForPermissions,
  landIntelligenceOfficerNavItemsForPermissions,
} from "@/modules/identity/platformPermissions";

export const SYSTEM_TITLE =
  "State Land Lease Information and Management System";

export const SYSTEM_TITLE_SINHALA =
  "රජයේ ඉඩම් බදු තොරතුරු සහ කළමනාකරණ පද්ධතිය";

export const SYSTEM_TITLE_TAMIL =
  "அரச காணி தொடர்பான தகவல் மற்றும் முகாமைத்துவ முறைமை";

/** Top-level module picker (home). */
export const MAIN_MENU_PATH = "/";

export const LAND_INTELLIGENCE_BASE = "/land-intelligence";

export type NavItem = {
  label: string;
  href: string;
  icon: string;
  /** Emphasise the primary workflow entry in the sidebar. */
  primary?: boolean;
};

/** Only routes that are implemented and functional in this frontend. */
export const component01NavItems: NavItem[] = [
  { label: "Dashboard", href: LAND_INTELLIGENCE_BASE, icon: "▦" },
  {
    label: "Find Suitable Land",
    href: `${LAND_INTELLIGENCE_BASE}/find-suitable-land`,
    icon: "✦",
    primary: true,
  },
  {
    label: "Saved parcels",
    href: `${LAND_INTELLIGENCE_BASE}/shortlist`,
    icon: "★",
  },
  {
    label: "Parcel Intelligence",
    href: `${LAND_INTELLIGENCE_BASE}/parcels`,
    icon: "▤",
  },
  {
    label: "My requests",
    href: `${LAND_INTELLIGENCE_BASE}/my-requests`,
    icon: "☰",
  },
  {
    label: "Knowledge Graph",
    href: `${LAND_INTELLIGENCE_BASE}/knowledge-graph`,
    icon: "◎",
  },
];

/** Shown only when the API research-demo officer NIC lookup gate is active. */
export const officerLeaseInterestLookupNavItem: NavItem = {
  label: "Applicants lookup",
  href: `${LAND_INTELLIGENCE_BASE}/officer/lease-interest-lookup`,
  icon: "⚑",
};

export const officerLeaseInterestQueueNavItem: NavItem = {
  label: "Verification queue",
  href: `${LAND_INTELLIGENCE_BASE}/officer/lease-interest-queue`,
  icon: "⚑",
};

export const officerLeaseInterestValuationQueueNavItem: NavItem = {
  label: "Officer valuation queue",
  href: `${LAND_INTELLIGENCE_BASE}/officer/lease-interest-valuation-queue`,
  icon: "⚑",
};

export const authorityLeaseInterestQueueNavItem: NavItem = {
  label: "Authority review queue",
  href: `${LAND_INTELLIGENCE_BASE}/authority/lease-interest-queue`,
  icon: "⚖",
};

const landIntelligenceOfficerAuthorityNavExtras: NavItem[] = [
  officerLeaseInterestQueueNavItem,
  officerLeaseInterestValuationQueueNavItem,
  officerLeaseInterestLookupNavItem,
  authorityLeaseInterestQueueNavItem,
];

/** Platform sign-in usernames allowed to see officer / authority Land Intelligence queues. */
export const LAND_INTELLIGENCE_PRIVILEGED_PLATFORM_USERNAMES = new Set([
  "valuation",
  "commissioner",
]);

export function canSeeLandIntelligenceOfficerAuthorityNav(
  platformUsername: string | undefined | null,
): boolean {
  if (!platformUsername?.trim()) {
    return false;
  }
  return LAND_INTELLIGENCE_PRIVILEGED_PLATFORM_USERNAMES.has(
    platformUsername.trim().toLowerCase(),
  );
}

export function isLandIntelligenceOfficerOrAuthorityRoute(pathname: string): boolean {
  const normalized = pathname.split("?")[0].replace(/\/$/, "") || "/";
  const base = LAND_INTELLIGENCE_BASE.replace(/\/$/, "");
  if (!normalized.startsWith(base)) {
    return false;
  }
  const rest = normalized.slice(base.length);
  return (
    rest.startsWith("/officer") ||
    rest.startsWith("/authority")
  );
}

/** Full Component 1 sidebar: applicant, officer, and authority routes (research demo). */
export function landIntelligenceFullNavItems(): NavItem[] {
  const seen = new Set(component01NavItems.map((item) => item.href));
  const merged: NavItem[] = [...component01NavItems];
  for (const item of landIntelligenceOfficerAuthorityNavExtras) {
    if (!seen.has(item.href)) {
      seen.add(item.href);
      merged.push(item);
    }
  }
  return merged;
}

/** Applicant sidebar for general users; queue-only sidebar for officers with LI permissions. */
export function landIntelligenceNavItemsForPermissions(
  permissions: readonly string[] | undefined,
  tokenRole?: string,
): NavItem[] {
  const officerOnly =
    canUseLandIntelligenceOfficerNav(permissions) &&
    !canUseLandIntelligenceApplicantNav(permissions, tokenRole);
  if (officerOnly) {
    return landIntelligenceOfficerNavItemsForPermissions(permissions) as NavItem[];
  }
  const items: NavItem[] = [...component01NavItems];
  if (canUseLandIntelligenceOfficerNav(permissions)) {
    for (const extra of landIntelligenceOfficerNavItemsForPermissions(permissions) as NavItem[]) {
      if (!items.some((item) => item.href === extra.href)) items.push(extra);
    }
  }
  return items;
}

export function landIntelligenceHomeForPermissionsNav(
  permissions: readonly string[] | undefined,
): string {
  return landIntelligenceHomeForPermissions(permissions);
}

/** @deprecated Use landIntelligenceNavItemsForPermissions when identity permissions are available. */
export function landIntelligenceNavItemsForPlatformUser(
  platformUsername: string | undefined | null,
): NavItem[] {
  if (!canSeeLandIntelligenceOfficerAuthorityNav(platformUsername)) {
    return [...component01NavItems];
  }
  return [...landIntelligenceOfficerAuthorityNavExtras];
}

/** @deprecated Use landIntelligenceHomeForPermissionsNav. */
export function landIntelligenceHomeForPlatformUser(
  platformUsername: string | undefined | null,
): string {
  const normalized = platformUsername?.trim().toLowerCase();
  if (normalized === "commissioner") {
    return authorityLeaseInterestQueueNavItem.href;
  }
  if (normalized === "valuation") {
    return officerLeaseInterestValuationQueueNavItem.href;
  }
  if (canSeeLandIntelligenceOfficerAuthorityNav(platformUsername)) {
    return officerLeaseInterestQueueNavItem.href;
  }
  return LAND_INTELLIGENCE_BASE;
}

/** Applicant-facing Land Intelligence routes (hidden from valuation / commissioner nav). */
export function isLandIntelligenceApplicantWorkspaceRoute(
  pathname: string,
): boolean {
  if (isLandIntelligenceOfficerOrAuthorityRoute(pathname)) {
    return false;
  }

  const normalized = pathname.split("?")[0].replace(/\/$/, "") || "/";
  const base = LAND_INTELLIGENCE_BASE.replace(/\/$/, "");
  if (!normalized.startsWith(base)) {
    return false;
  }

  const rest = normalized.slice(base.length);
  if (!rest || rest === "") {
    return true;
  }

  if (rest.startsWith("/parcels") || rest.startsWith("/parcel-intelligence")) {
    return false;
  }

  return true;
}

export const LEASE_FILE_WORKSPACE_BASE = "/lease-file-workspace";

export const leaseFileWorkspaceNavItems: NavItem[] = [
  {
    label: "File search",
    href: `${LEASE_FILE_WORKSPACE_BASE}/file-search`,
    icon: "⌕",
    primary: true,
  },
  {
    label: "Required documents",
    href: `${LEASE_FILE_WORKSPACE_BASE}/required-documents`,
    icon: "☰",
  },
  {
    label: "Agency clearance",
    href: `${LEASE_FILE_WORKSPACE_BASE}/agency-clearance`,
    icon: "⚑",
  },
  {
    label: "Procedure progress",
    href: `${LEASE_FILE_WORKSPACE_BASE}/procedure-progress`,
    icon: "◎",
  },
];

export const WORKFLOW_GOVERNANCE_BASE = "/workflow-governance";

export const applicantWorkflowNavItems: NavItem[] = [
  {
    label: "My applications",
    href: `${WORKFLOW_GOVERNANCE_BASE}/applicant/cases`,
    icon: "01",
  },
  {
    label: "Upload application",
    href: `${WORKFLOW_GOVERNANCE_BASE}/applicant/intake`,
    icon: "02",
    primary: true,
  },
];

/** The ordinary DS review workspace. Assignment is intentionally absent. */
export const dsOfficerWorkflowNavItems: NavItem[] = [
  {
    label: "My case queue",
    href: `${WORKFLOW_GOVERNANCE_BASE}/cases`,
    icon: "01",
    primary: true,
  },
];

/** Senior DS staff see assignment visibility only, never the fact-review workspace. */
export const seniorDsWorkflowNavItems: NavItem[] = [
  {
    label: "Unassigned cases",
    href: `${WORKFLOW_GOVERNANCE_BASE}/assignments`,
    icon: "01",
    primary: true,
  },
  {
    label: "Assigned cases",
    href: `${WORKFLOW_GOVERNANCE_BASE}/assignments?view=assigned`,
    icon: "02",
  },
];

/** Compatibility export for existing callers. */
export const officerWorkflowNavItems = dsOfficerWorkflowNavItems;

/** Fallback before a local session is resolved. Sidebar selects the role-specific set. */
export const workflowGovernanceNavItems: NavItem[] = [
  ...applicantWorkflowNavItems,
  ...officerWorkflowNavItems,
];

export type ModuleLandingLink = {
  id: string;
  title: string;
  href: string;
  available: boolean;
  description: string;
  highlights?: string[];
};

export const moduleLandingLinks: ModuleLandingLink[] = [
  {
    id: "component-01",
    title: "Land Intelligence and Spatial Recommendation",
    href: LAND_INTELLIGENCE_BASE,
    available: true,
    description:
      "Ranked parcel search, cadastral intelligence, and preliminary lease-interest workflows for applicants, officers, and authority (research demo).",
    highlights: ["Spatial search", "Lease interest"],
  },
  {
    id: "component-02",
    title: "Financial Intelligence & Proposal Support",
    href: "/component-02",
    available: true,
    description:
      "Financial assessment and proposal design preview for lease economics and supporting analysis.",
    highlights: ["Preview"],
  },
  {
    id: "lease-file-workspace",
    title: "Lease File Workspace",
    href: `${LEASE_FILE_WORKSPACE_BASE}/file-search`,
    available: true,
    description:
      "Divisional Secretariat long-term lease file workflow — search, official checklists, agency clearances, and procedure progress.",
    highlights: ["DS intake", "Checklists"],
  },
  {
    id: "component-03",
    title: "Workflow Governance",
    href: "/component-03",
    available: true,
    description:
      "Case intake, OCR fact extraction, human verification, and institutional workflow tracking.",
    highlights: ["OCR", "Case queue"],
  },
  {
    id: "component-04",
    title: "Governance Intelligence",
    href: "/component-04",
    available: true,
    description:
      "Governance intelligence, conflict checks, and screening oversight for regulatory assessments.",
    highlights: ["Conflict checks"],
  },
];