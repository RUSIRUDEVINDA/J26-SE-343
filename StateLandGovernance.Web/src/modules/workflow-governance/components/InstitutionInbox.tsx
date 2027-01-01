"use client";
import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { apiGet } from "@/lib/apiClient";
import { workflowAuthRole, workflowDevelopmentHeaders } from "../services/workflowDevelopmentHeaders";
import {
  dueDateLabel, filterInbox, inboxCounts, inboxPath, ruleLabel, stageHref, valueOrDash, waitingLabel,
  type InboxFilter, type InboxItem,
} from "../services/institutionInbox";

const FILTERS: { id: InboxFilter; label: string }[] = [{ id: "waiting", label: "Waiting" }, { id: "decided", label: "Decided" }, { id: "all", label: "All" }];

/** Stages from every case that belong to your own institution. Open one to read the request and record the decision there. */
export function InstitutionInbox() {
  const [items, setItems] = useState<InboxItem[]>(); const [error, setError] = useState(""); const [filter, setFilter] = useState<InboxFilter>("waiting");
  useEffect(() => {
    let live = true;
    apiGet<InboxItem[]>(inboxPath("all"), workflowDevelopmentHeaders("officer"), workflowAuthRole("officer"))
      .then((rows) => { if (live) setItems(rows); })
      .catch((e: unknown) => { if (live) setError(e instanceof Error ? e.message : "The inbox could not be loaded."); });
    return () => { live = false; };
  }, []);
  const shown = useMemo(() => filterInbox(items ?? [], filter), [items, filter]);
  const counts = useMemo(() => inboxCounts(items ?? []), [items]);
  return <section aria-label="Institution inbox"><h1>Institution inbox</h1>
    <p>Work assigned to your institution across all cases. Decisions are recorded on the request page, not here.</p>
    {error && <p role="alert">{error}</p>}
    {!items && !error && <p>Loading…</p>}
    {items && <>
      <div role="group" aria-label="Filter">{FILTERS.map((f) =>
        <button key={f.id} type="button" aria-pressed={filter === f.id} onClick={() => setFilter(f.id)}>
          {f.label}{f.id !== "all" ? ` (${counts[f.id]})` : ` (${items.length})`}</button>)}</div>
      {shown.length === 0 ? <p>{filter === "waiting" ? "Nothing is waiting for your institution." : filter === "decided" ? "No recent decisions." : "No stages for your institution."}</p> :
        <table><thead><tr><th>Case</th><th>Land use</th><th>Extent</th><th>District</th><th>Lease period</th><th>Purpose</th><th>Stage</th><th>Status</th><th>Due date</th><th>Waited</th><th>Added by</th><th /></tr></thead>
          <tbody>{shown.map((i) => <tr key={`${i.caseId}-${i.stageId}`}>
            <td>{i.caseReference}</td><td>{valueOrDash(i.landUse)}</td><td>{valueOrDash(i.extent)}</td><td>{valueOrDash(i.district)}</td><td>{valueOrDash(i.leasePeriod)}</td><td>{valueOrDash(i.purpose)}</td>
            <td>{i.stageName}</td><td>{i.status === "Decided" ? `Decided: ${i.outcome ?? "recorded"}` : "Waiting"}</td>
            <td title={i.dueDateBasis}>{dueDateLabel(i)}</td><td>{waitingLabel(i.waitingHours)}</td><td>{ruleLabel(i.ruleIds)}</td>
            <td><Link href={stageHref(i)}>{i.status === "Waiting" ? "Open request" : "View"}</Link></td></tr>)}</tbody></table>}
    </>}
  </section>;
}
