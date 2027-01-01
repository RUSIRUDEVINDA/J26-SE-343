"use client";
import { useEffect, useState } from "react";
import { apiGet } from "@/lib/apiClient";
import { workflowAuthRole, workflowDevelopmentHeaders } from "../services/workflowDevelopmentHeaders";
import { documentLabel, documentsPath, type RequiredDocument } from "../services/institutionInbox";

/** The documents your institution must submit for a case, from the supplied project catalogue. Read-only. */
export function RequiredDocumentsPanel() {
  const [docs, setDocs] = useState<RequiredDocument[]>(); const [failed, setFailed] = useState(false);
  useEffect(() => {
    let live = true;
    apiGet<RequiredDocument[]>(documentsPath, workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"))
      .then((rows) => { if (live) setDocs(rows); }).catch(() => { if (live) setFailed(true); });
    return () => { live = false; };
  }, []);
  if (failed || !docs) return null;
  return <section aria-label="Documents your institution must submit"><h2>Documents your institution must submit</h2>
    {docs.length === 0 ? <p>No documents are required from your institution.</p> :
      <ul>{docs.map((d) => <li key={d.code}>{documentLabel(d)}{d.applicability ? ` — ${d.applicability}` : ""}</li>)}</ul>}
  </section>;
}
