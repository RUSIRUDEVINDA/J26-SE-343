"use client";

import { useEffect, useState } from "react";
import { apiDownloadBlob } from "@/lib/apiClient";
import { Button } from "@/shared/components/Button";
import { workflowAuthRole, workflowDevelopmentHeaders } from "../services/workflowDevelopmentHeaders";
import styles from "./ProposalEvidenceViewer.module.css";

export function ProposalEvidenceViewer({ caseId, documentId, versionId, pageNumber }: {
  caseId: string;
  documentId?: string;
  versionId?: string;
  pageNumber?: number | null;
}) {
  const [url, setUrl] = useState<string>();
  const [error, setError] = useState("");
  const [open, setOpen] = useState(false);

  useEffect(() => { setOpen(false); }, [caseId, documentId, versionId]);
  useEffect(() => {
    let active = true;
    let objectUrl: string | undefined;
    setUrl(undefined);
    setError("");
    if (open && documentId && versionId) {
      apiDownloadBlob(
        `/api/workflow-governance/cases/${caseId}/documents/${documentId}/versions/${versionId}/download`,
        workflowAuthRole("officer"),
        workflowDevelopmentHeaders("officer"),
      )
        .then(blob => {
          if (active) {
            objectUrl = URL.createObjectURL(!blob.type || blob.type === "application/octet-stream"
              ? new Blob([blob], { type: "application/pdf" })
              : blob);
            setUrl(objectUrl);
          }
        })
        .catch(() => { if (active) setError("We couldn’t open the proposal PDF. Check your case access and try again."); });
    }
    return () => {
      active = false;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [caseId, documentId, versionId, open]);

  return (
    <aside className={styles.viewer} aria-label="Proposal PDF source">
      <div className={styles.viewerHeader}>
        <div>
          <strong>Proposal PDF</strong>
          <p>{pageNumber ? `Showing page ${pageNumber}` : "Open the original document to check this value."}</p>
        </div>
        {documentId && versionId && !open && <Button variant="secondary" onClick={() => setOpen(true)}>Open PDF</Button>}
        {open && <Button variant="secondary" onClick={() => setOpen(false)}>Close PDF</Button>}
      </div>
      {!documentId || !versionId ? (
        <p className={styles.notice}>Select a Proposal version before opening its PDF.</p>
      ) : open ? (
        error ? <p className={styles.error} role="alert">{error}</p> : url ? (
          <>
            <a className={styles.newTab} href={url} target="_blank" rel="noopener noreferrer">Open PDF in new tab</a>
            <iframe className={styles.pdfFrame} title="Selected Proposal PDF" src={`${url}#page=${pageNumber || 1}`} />
          </>
        ) : <p className={styles.notice} role="status">Loading proposal PDF…</p>
      ) : <p className={styles.notice}>The verified document version will open here for source review.</p>}
    </aside>
  );
}
