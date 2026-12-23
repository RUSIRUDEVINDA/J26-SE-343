"use client";
import { InstitutionInbox } from "@/modules/workflow-governance/components/InstitutionInbox";
import { PageHeading, PageLayout } from "@/shared/components/PageLayout";
import { officerWorkflowNavItems, WORKFLOW_GOVERNANCE_BASE } from "@/shared/constants/navigation";

export default function InstitutionInboxPage() {
  return <PageLayout navigationItems={officerWorkflowNavItems} navigationBasePath={WORKFLOW_GOVERNANCE_BASE}>
    <PageHeading title="Institution inbox" subtitle="Requests waiting for your institution, and recent decisions." />
    <InstitutionInbox />
  </PageLayout>;
}
