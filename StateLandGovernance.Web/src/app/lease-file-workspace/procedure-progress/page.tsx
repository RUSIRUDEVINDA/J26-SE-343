import { PageHeading } from "@/shared/components/PageLayout";
import { ProcedureProgressView } from "@/modules/lease-file-workspace/components/ProcedureProgressView";

export default function LeaseProcedureProgressPage() {
  return (
    <>
      <PageHeading
        title="Procedure progress"
        subtitle="DS-led long-term lease route aligned with published checklists"
      />
      <ProcedureProgressView />
    </>
  );
}