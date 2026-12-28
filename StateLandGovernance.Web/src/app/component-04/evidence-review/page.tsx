import { CaseEvidenceReviewForm } from "@/modules/component-04/components/CaseEvidenceReviewForm";

export default async function Page({ searchParams }: { searchParams: Promise<{ caseId?: string }> }) {
  const { caseId = "" } = await searchParams;
  return <CaseEvidenceReviewForm initialCaseId={caseId} />;
}
