import { CaseEvidenceReviewForm } from "@/modules/component-04/components/CaseEvidenceReviewForm";

export default async function Page({ searchParams }: { searchParams: Promise<{ caseId?: string; parcelId?: string }> }) {
  const { caseId = "", parcelId = "" } = await searchParams;
  return <CaseEvidenceReviewForm initialCaseId={caseId} initialParcelId={parcelId} />;
}
