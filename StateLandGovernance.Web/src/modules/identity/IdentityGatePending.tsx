"use client";

import { PageLayout } from "@/shared/components/PageLayout";
import { LoadingState } from "@/shared/components/LoadingState";

/** Full chrome while identity restore or auth redirect runs — avoids a blank page with plain text. */
export function IdentityGatePending() {
  return (
    <PageLayout showSidebar={false} showDevelopmentSessionBar={false}>
      <LoadingState centered message="" />
    </PageLayout>
  );
}