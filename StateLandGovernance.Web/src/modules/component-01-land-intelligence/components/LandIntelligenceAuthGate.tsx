"use client";

import { usePathname, useRouter } from "next/navigation";
import {
  useEffect,
  useSyncExternalStore,
  useState,
  type ReactNode,
} from "react";
import { LoadingState } from "@/shared/components/LoadingState";
import { PageLayout } from "@/shared/components/PageLayout";
import { LAND_INTELLIGENCE_BASE } from "@/shared/constants/navigation";
import {
  ensureApplicantAccessToken,
  ensureAuthorityAccessToken,
  ensureOfficerAccessToken,
} from "../utils/landIntelligenceSession";
import type { LandIntelligenceMockRole } from "../utils/mockLandIntelligenceAuth";
import {
  ensureMockLandIntelligenceSessionForPath,
  isLandIntelligencePathAllowed,
  landIntelligenceNavItemsForRole,
  mockLandIntelligenceHome,
  readMockLandIntelligenceSession,
  subscribeMockLandIntelligenceAuth,
} from "../utils/mockLandIntelligenceAuth";

function getServerSession() {
  return null;
}

const TOKEN_ERROR_MESSAGE =
  "Could not start a research-demo API session. Ensure the local API is running with Land Intelligence research-demo auth enabled.";

function ensureAccessTokenForMockRole(
  role: LandIntelligenceMockRole,
): Promise<string | null> {
  if (role === "officer") {
    return ensureOfficerAccessToken();
  }
  if (role === "authority") {
    return ensureAuthorityAccessToken();
  }
  return ensureApplicantAccessToken();
}

export function LandIntelligenceAuthGate({ children }: { children: ReactNode }) {
  const router = useRouter();
  const pathname = usePathname();
  const session = useSyncExternalStore(
    subscribeMockLandIntelligenceAuth,
    readMockLandIntelligenceSession,
    getServerSession,
  );
  const [tokenReady, setTokenReady] = useState(false);
  const [tokenError, setTokenError] = useState<string | null>(null);

  useEffect(() => {
    const route = pathname || LAND_INTELLIGENCE_BASE;
    const activeSession = ensureMockLandIntelligenceSessionForPath(route);

    setTokenError(null);

    if (!isLandIntelligencePathAllowed(route, activeSession.role)) {
      router.replace(mockLandIntelligenceHome(activeSession.role));
      return;
    }

    let cancelled = false;
    setTokenReady(false);
    const ensureToken = ensureAccessTokenForMockRole(activeSession.role);

    void ensureToken.then((token) => {
      if (cancelled) {
        return;
      }
      if (!token) {
        setTokenError(TOKEN_ERROR_MESSAGE);
        return;
      }
      setTokenReady(true);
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
      navigationItems={landIntelligenceNavItemsForRole(session.role)}
      navigationLabel="Land Intelligence navigation"
      navigationBasePath={LAND_INTELLIGENCE_BASE}
      appendResearchDemoNav={false}
    >
      {children}
    </PageLayout>
  );
}