"use client";

import type { ReactNode } from "react";
import { PageLayout } from "@/shared/components/PageLayout";
import {
  LEASE_FILE_WORKSPACE_BASE,
  leaseFileWorkspaceNavItems,
} from "@/shared/constants/navigation";
import { LeaseWorkflowStepper } from "./LeaseWorkflowStepper";

export function LeaseFileWorkspaceLayout({ children }: { children: ReactNode }) {
  return (
    <PageLayout
      showSidebar
      showDevelopmentSessionBar={false}
      navigationItems={leaseFileWorkspaceNavItems}
      navigationLabel="Lease file workspace"
      navigationBasePath={LEASE_FILE_WORKSPACE_BASE}
      appendResearchDemoNav={false}
    >
      <LeaseWorkflowStepper />
      {children}
    </PageLayout>
  );
}