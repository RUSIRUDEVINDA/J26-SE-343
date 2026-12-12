import { PageHeading } from "@/shared/components/PageLayout";
import { RequiredDocumentsView } from "@/modules/lease-file-workspace/components/RequiredDocumentsView";

export default function RequiredDocumentsPage() {
  return (
    <>
      <PageHeading
        title="Required documents"
        subtitle="PLC Form 01 and DS checklist items by lease purpose"
      />
      <RequiredDocumentsView />
    </>
  );
}