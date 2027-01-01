import { PageHeading } from "@/shared/components/PageLayout";
import { AgencyClearanceView } from "@/modules/lease-file-workspace/components/AgencyClearanceView";

export default function AgencyClearancePage() {
  return (
    <>
      <PageHeading
        title="Agency clearance"
        subtitle="DS, PLC, LCGD, and line agency clearance records"
      />
      <AgencyClearanceView />
    </>
  );
}