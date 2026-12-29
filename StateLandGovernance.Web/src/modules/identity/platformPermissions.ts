export const PlatformPermissions = {
  Admin: "platform.admin",
  UsersManage: "users.manage",
  UsersView: "users.view",
  LandIntelligenceApplicant: "land_intelligence.applicant",
  LandIntelligenceOfficerVerify: "land_intelligence.officer.verify",
  LandIntelligenceOfficerValuation: "land_intelligence.officer.valuation",
  LandIntelligenceOfficerLookup: "land_intelligence.officer.lookup",
  LandIntelligenceAuthorityDecide: "land_intelligence.authority.decide",
} as const;

export function hasPermission(
  permissions: readonly string[] | undefined,
  permission: string,
): boolean {
  if (!permissions?.length) return false;
  if (permissions.includes(PlatformPermissions.Admin)) return true;
  return permissions.includes(permission);
}

export function canManageUsers(permissions: readonly string[] | undefined): boolean {
  return hasPermission(permissions, PlatformPermissions.UsersManage);
}

export function canUseLandIntelligenceApplicantNav(
  permissions: readonly string[] | undefined,
): boolean {
  return hasPermission(permissions, PlatformPermissions.LandIntelligenceApplicant);
}

export function canUseLandIntelligenceOfficerNav(
  permissions: readonly string[] | undefined,
): boolean {
  return (
    hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerVerify) ||
    hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerValuation) ||
    hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerLookup)
  );
}

export function landIntelligenceOfficerNavItemsForPermissions(
  permissions: readonly string[] | undefined,
) {
  const items = [];
  if (hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerVerify)) {
    items.push({ label: "Verification queue", href: "/land-intelligence/officer/lease-interest-queue", icon: "⚑" });
  }
  if (hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerValuation)) {
    items.push({ label: "Officer valuation queue", href: "/land-intelligence/officer/lease-interest-valuation-queue", icon: "⚑" });
  }
  if (hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerLookup)) {
    items.push({ label: "Applicants lookup", href: "/land-intelligence/officer/lease-interest-lookup", icon: "⚑" });
  }
  if (hasPermission(permissions, PlatformPermissions.LandIntelligenceAuthorityDecide)) {
    items.push({ label: "Authority review queue", href: "/land-intelligence/authority/lease-interest-queue", icon: "⚖" });
  }
  return items;
}

export function landIntelligenceHomeForPermissions(
  permissions: readonly string[] | undefined,
): string {
  if (hasPermission(permissions, PlatformPermissions.LandIntelligenceAuthorityDecide)) {
    return "/land-intelligence/authority/lease-interest-queue";
  }
  if (hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerValuation)) {
    return "/land-intelligence/officer/lease-interest-valuation-queue";
  }
  if (hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerVerify)) {
    return "/land-intelligence/officer/lease-interest-queue";
  }
  return "/land-intelligence";
}