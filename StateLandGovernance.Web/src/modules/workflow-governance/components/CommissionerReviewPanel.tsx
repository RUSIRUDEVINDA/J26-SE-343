"use client";

import { useState, type FormEvent } from "react";
import { Button } from "@/shared/components/Button";
import { auditEntries, referralConditions, referralEvidence, releaseReasonProblem, RELEASE_REASON_MAX, type CommissionerReview } from "../services/commissionerReview";

export type CommissionerReviewPanelProps = {
  review: CommissionerReview | null | undefined;
  /** Called with the reason. The server accepts it only for an account with the CommissionerReviewer capability for this case. */
  onRelease?: (reason: string) => void;
  releasing?: boolean;
  /** The server's own refusal, such as a 403 for someone without the capability. */
  releaseError?: string | null;
  /** True when the assigned officer declared that C1 has no parcel for this case; the Commissioner sees the label. */
  noC1SpatialEvidence?: boolean;
};

/** For the Land Commissioner: why the case stopped, the conditions (notes only), the audit entries, and the release control. */
export function CommissionerReviewPanel({ review, onRelease, releasing, releaseError, noC1SpatialEvidence }: CommissionerReviewPanelProps) {
  const [reason, setReason] = useState("");
  const [problem, setProblem] = useState<string | null>(null);
  if (!review) return null;
  const submit = (event: FormEvent) => {
    event.preventDefault();
    const found = releaseReasonProblem(reason);
    if (found) { setProblem(found); return; }
    setProblem(null); onRelease?.(reason.trim());
  };
  const audit = auditEntries(review);
  return (
    <section aria-label="Commissioner review" data-commissioner-review={review.isOpen ? "open" : "released"}>
      <h3>{review.isOpen ? "Held for the Land Commissioner's review" : "Commissioner review released"}</h3>
      <p>Process reference: {review.processReference}. Started {review.startedAt}.</p>
      {noC1SpatialEvidence && <p data-no-c1-spatial-evidence><strong>No C1 spatial evidence:</strong> the assigned officer declared that C1 has no parcel for this proposal. Not assessed: parcel overlap and existing-lease checks. This is a decision taken with that knowledge.</p>}
      {review.referrals.map((r) => (
        <article key={r.id} data-referral={r.source}>
          <p><strong>Why the case stopped:</strong> {r.reason}</p>
          {referralConditions(r).length > 0 && (<><strong>Conditions (notes for the Commissioner, never applied automatically)</strong>
            <ul>{referralConditions(r).map((c) => <li key={c}>{c}</li>)}</ul></>)}
          {referralEvidence(r).length > 0 && <small>Evidence: {referralEvidence(r).join(", ")}</small>}
        </article>
      ))}
      <h4>Audit entries</h4>
      <ul aria-label="Commissioner review audit">{audit.map((a) => <li key={`${a.at}-${a.text}`}>{a.at} — {a.text}</li>)}</ul>
      {review.isOpen && onRelease && (
        <form onSubmit={submit} aria-label="Release the case">
          <label htmlFor="commissioner-release-reason">Reason for releasing the case (recorded with your name)</label>
          <textarea id="commissioner-release-reason" value={reason} onChange={(event) => setReason(event.target.value)} rows={2}
            maxLength={RELEASE_REASON_MAX} disabled={releasing} aria-invalid={problem ? true : undefined} />
          {problem && <small role="alert">{problem}</small>}
          {releaseError && <small role="alert">{releaseError}</small>}
          <Button type="submit" variant="secondary" disabled={releasing}>{releasing ? "Releasing…" : "Release the case"}</Button>
          <small>Only the Land Commissioner (CommissionerReviewer capability for this case) can release it.</small>
        </form>
      )}
    </section>
  );
}
