import { HeaderSignInAction } from "@/shared/components/HeaderSignInAction";
import { ModuleLanding } from "@/shared/components/ModuleLanding";
import { PageLayout } from "@/shared/components/PageLayout";

export default function HomePage() {
  return (
    <PageLayout
      showSidebar={false}
      showDevelopmentSessionBar={false}
      headerActions={<HeaderSignInAction />}
    >
      <ModuleLanding />
    </PageLayout>
  );
}