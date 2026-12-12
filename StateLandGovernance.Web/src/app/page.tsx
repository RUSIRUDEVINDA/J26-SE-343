import Link from "next/link";
import { HeaderSignInAction } from "@/shared/components/HeaderSignInAction";
import { PageLayout, PageHeading } from "@/shared/components/PageLayout";
import { moduleLandingLinks } from "@/shared/constants/navigation";
import {GovernanceModuleLink} from "@/modules/component-04/components/GovernanceModuleLink";

export default function HomePage() {
  return (
    <PageLayout
      showSidebar={false}
      showDevelopmentSessionBar={false}
      headerActions={<HeaderSignInAction />}
    >
      <PageHeading
        title="State Land Lease Information and Management System"
        subtitle="Select a platform module — Land Intelligence, Lease File Workspace, Financial Intelligence preview, and more."
      />
      <div className="landingGrid">
        {moduleLandingLinks.map((module) =>
          module.id==="component-04"?<GovernanceModuleLink key={module.id}/>:module.available ? (
            <Link key={module.id} href={module.href} className="landingCard">
              <h2>{module.title}</h2>
              <p>
                {module.id === "component-02"
                  ? "Open the financial assessment and proposal design preview."
                  : module.id === "component-03"
                    ? "Case intake, OCR fact extraction, human verification and workflow tracking."
                    : module.id === "component-04"
                      ? "Governance intelligence, conflict checks, and screening oversight."
                      : module.id === "lease-file-workspace"
                        ? "DS long-term lease file workflow — search, official checklists, clearances, and procedure progress."
                        : "Open module dashboard and spatial recommendation tools."}
              </p>
            </Link>
          ) : (
            <div
              key={module.id}
              className="landingCard landingCardDisabled"
              aria-disabled
            >
              <h2>{module.title}</h2>
              <p>Coming soon — owned by another component.</p>
            </div>
          ),
        )}
      </div>
    </PageLayout>
  );
}
