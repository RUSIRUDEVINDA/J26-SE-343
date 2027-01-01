"use client";

import { usePathname, useRouter } from "next/navigation";
import {
  useEffect,
  useState,
  useSyncExternalStore,
  type ReactNode,
} from "react";
import { LoadingState } from "@/shared/components/LoadingState";
import { PageLayout } from "@/shared/components/PageLayout";
import { readDevelopmentSession } from "@/lib/developmentSession";
import {
  isLandIntelligenceApplicantWorkspaceRoute,
  isLandIntelligenceOfficerOrAuthorityRoute,
  LAND_INTELLIGENCE_BASE,
  landIntelligenceHomeForPermissionsNav,
  landIntelligenceNavItemsForPermissions,
  landIntelligenceHomeForPlatformUser,
  landIntelligenceNavItemsForPlatformUser,
  canSeeLandIntelligenceOfficerAuthorityNav,
} from "@/shared/constants/navigation";
import { identityMode } from "@/modules/identity/identityMode";
import { currentIdentitySession } from "@/modules/identity/session";
import {
  canUseLandIntelligenceApplicantNav,
  canUseLandIntelligenceOfficerNav,
  hasPermission,
  PlatformPermissions,
} from "@/modules/identity/platformPermissions";
import {
  ensureApplicantAccessToken,
  ensureAuthorityAccessToken,
  ensureOfficerAccessToken,
} from "../utils/landIntelligenceSession";
import type { LandIntelligenceMockRole } from "../utils/mockLandIntelligenceAuth";
import {
  ensureMockLandIntelligenceSessionForPath,
  isLandIntelligencePathAllowed,
  mockLandIntelligenceHome,
  readMockLandIntelligenceSession,
  subscribeMockLandIntelligenceAuth,
} from "../utils/mockLandIntelligenceAuth";

const TOKEN_ERROR_MESSAGE =
  "Could not start a research-demo API session. Ensure the local API is running with Land Intelligence research-demo auth enabled.";

function ensureAccessTokenForMockRole(
  role: LandIntelligenceMockRole,
): Promise<string | null> {
  if (role === "officer") return ensureOfficerAccessToken();
  if (role === "authority") return ensureAuthorityAccessToken();
  return ensureApplicantAccessToken();
}

function canAccessOfficerRoute(
  permissions: readonly string[] | undefined,
  pathname: string,
): boolean {
  if (pathname.includes("/officer/lease-interest-valuation")) {
    return hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerValuation);
  }
  if (pathname.includes("/officer/lease-interest-lookup")) {
    return hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerLookup);
  }
  if (pathname.includes("/officer/")) {
    return hasPermission(permissions, PlatformPermissions.LandIntelligenceOfficerVerify);
  }
  if (pathname.includes("/authority/")) {
    return hasPermission(permissions, PlatformPermissions.LandIntelligenceAuthorityDecide);
  }
  return false;
}

function LegacyLandIntelligenceAuthGate({ children }: { children: ReactNode }) {
  const router = useRouter();
  const pathname = usePathname();
  const session = useSyncExternalStore(
    subscribeMockLandIntelligenceAuth,
    readMockLandIntelligenceSession,
    () => null,
  );
  const [tokenReady, setTokenReady] = useState(false);
  const [tokenError, setTokenError] = useState<string | null>(null);
  const [platformUsername, setPlatformUsername] = useState<string | undefined>();

  useEffect(() => {
    const updatePlatformUser = () => {
      setPlatformUsername(readDevelopmentSession()?.user.username);
    };
    updatePlatformUser();
    window.addEventListener("development-session-changed", updatePlatformUser);
    return () => {
      window.removeEventListener("development-session-changed", updatePlatformUser);
    };
  }, []);

  useEffect(() => {
    const route = pathname || LAND_INTELLIGENCE_BASE;
    const signedInUsername = readDevelopmentSession()?.user.username;

    if (
      isLandIntelligenceOfficerOrAuthorityRoute(route) &&
      !canSeeLandIntelligenceOfficerAuthorityNav(signedInUsername)
    ) {
      router.replace(LAND_INTELLIGENCE_BASE);
      return;
    }

    if (
      canSeeLandIntelligenceOfficerAuthorityNav(signedInUsername) &&
      isLandIntelligenceApplicantWorkspaceRoute(route)
    ) {
      router.replace(landIntelligenceHomeForPlatformUser(signedInUsername));
      return;
    }

    const activeSession = ensureMockLandIntelligenceSessionForPath(route);
    setTokenError(null);

    if (!isLandIntelligencePathAllowed(route, activeSession.role)) {
      router.replace(mockLandIntelligenceHome(activeSession.role));
      return;
    }

    let cancelled = false;
    setTokenReady(false);
    void ensureAccessTokenForMockRole(activeSession.role).then((token) => {
      if (cancelled) return;
      if (!token) setTokenError(TOKEN_ERROR_MESSAGE);
      else setTokenReady(true);
    });
    return () => {
      cancelled = true;
    };
  }, [pathname, router]);

  if (tokenError) {
    return (
      <PageLayout showSidebar={false} showDevelopmentSessionBar={false}>
        <p role="alert">{tokenError}</p>
      </PageLayout>
    );
  }

  if (!session || !tokenReady) {
    return (
      <PageLayout showSidebar={false} showDevelopmentSessionBar={false}>
        <LoadingState message="Loading workspace…" />
      </PageLayout>
    );
  }

  return (
    <PageLayout
      showSidebar
      showDevelopmentSessionBar={false}
      navigationItems={landIntelligenceNavItemsForPlatformUser(platformUsername)}
      navigationLabel="Land Intelligence navigation"
      navigationBasePath={LAND_INTELLIGENCE_BASE}
      appendResearchDemoNav={false}
    >
      {children}
    </PageLayout>
  );
}

function StandardLandIntelligenceAuthGate({ children }: { children: ReactNode }) {
  const router = useRouter();
  const pathname = usePathname() || LAND_INTELLIGENCE_BASE;
  const identitySession = useSyncExternalStore(
    (listener) => {
      const handler = () => listener();
      window.addEventListener("development-session-changed", handler);
      return () => window.removeEventListener("development-session-changed", handler);
    },
    () => currentIdentitySession(),
    () => null,
  );

  useEffect(() => {
    if (!identitySession) {
      router.replace(`/sign-in?returnTo=${encodeURIComponent(pathname)}`);
      return;
    }
    const permissions = identitySession.user.permissions;
    const route = pathname;
    if (isLandIntelligenceOfficerOrAuthorityRoute(route) && !canAccessOfficerRoute(permissions, route)) {
      router.replace(landIntelligenceHomeForPermissionsNav(permissions));
      return;
    }
    const tokenRole = identitySession.user.tokenRole;
    if (
      canUseLandIntelligenceOfficerNav(permissions) &&
      !canUseLandIntelligenceApplicantNav(permissions, tokenRole) &&
      isLandIntelligenceApplicantWorkspaceRoute(route)
    ) {
      router.replace(landIntelligenceHomeForPermissionsNav(permissions));
    }
  }, [identitySession, pathname, router]);

  if (!identitySession) {
    return (
      <PageLayout showSidebar={false} showDevelopmentSessionBar={false}>
        <LoadingState message="Redirecting to sign in…" />
      </PageLayout>
    );
  }

  const permissions = identitySession.user.permissions;
  return (
    <PageLayout
      showSidebar
      showDevelopmentSessionBar={false}
      navigationItems={landIntelligenceNavItemsForPermissions(
        permissions,
        identitySession.user.tokenRole,
      )}
      navigationLabel="Land Intelligence navigation"
      navigationBasePath={LAND_INTELLIGENCE_BASE}
      appendResearchDemoNav={false}
    >
      {children}
    </PageLayout>
  );
}

export function LandIntelligenceAuthGate({ children }: { children: ReactNode }) {
  const mode = identityMode();
  if (mode === "standard" || mode === "dual") {
    return <StandardLandIntelligenceAuthGate>{children}</StandardLandIntelligenceAuthGate>;
  }
  return <LegacyLandIntelligenceAuthGate>{children}</LegacyLandIntelligenceAuthGate>;
}