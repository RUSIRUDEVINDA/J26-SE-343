/** The only thing an applicant is told about a Commissioner review: one plain line. No finding, rule code or reason is passed in or shown. */
export function ApplicantStatusLine({ statusLine }: { statusLine?: string | null }) {
  const text = statusLine?.trim();
  if (!text) return null;
  return <p role="status" data-applicant-status-line="true">{text}</p>;
}
