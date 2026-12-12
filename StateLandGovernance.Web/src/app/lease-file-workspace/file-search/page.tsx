import { PageHeading } from "@/shared/components/PageLayout";
import { FileSearchView } from "@/modules/lease-file-workspace/components/FileSearchView";

export default function LeaseFileSearchPage() {
  return (
    <>
      <PageHeading
        title="File search"
        subtitle="Search DS lease files — sample data aligned with official procedure"
      />
      <FileSearchView />
    </>
  );
}