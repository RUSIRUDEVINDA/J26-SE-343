"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { apiGet } from "@/lib/apiClient";
import { readDevelopmentSession } from "@/lib/developmentSession";
import { PageHeading, PageLayout } from "@/shared/components/PageLayout";
import { officerWorkflowNavItems, WORKFLOW_GOVERNANCE_BASE } from "@/shared/constants/navigation";
import styles from "../applicant/WorkflowTasks.module.css";

type Requests = { institution: string; executionStatus: string; requests: { stageId: string; code: string; status: string; href: string }[] };
export default function MyRequests() {
  const [state, setState] = useState<Requests>(); const [error, setError] = useState(""); const [commissioner] = useState(() => readDevelopmentSession()?.user.institution === "COMMISSIONER"); const [rejections, setRejections] = useState<string[]>();
  useEffect(() => { void apiGet<Requests>("/api/workflow-governance/cases/assigned-institutional-requests", undefined, "officer").then(setState).catch((e: Error) => setError(e.message)); if (commissioner) void apiGet<string[]>("/api/workflow-governance/cases/workflow-execution/rejected", undefined, "officer").then(setRejections).catch((e: Error) => setError(e.message)); }, [commissioner]);
  return <PageLayout navigationItems={officerWorkflowNavItems} navigationBasePath={WORKFLOW_GOVERNANCE_BASE}>
    <PageHeading title="My institutional tasks" subtitle="Open work assigned to your institution after an approved workflow is activated." />
    <p><Link href="/workflow-governance/inbox">Open the institution inbox (all cases)</Link></p>
    {error && <p className={styles.error} role="alert">{error}</p>}
    {!state && !error && <p className={styles.message}>Loading assigned tasks…</p>}
    {state && <><section className={styles.summary} aria-label="Task summary"><div><span>Institution</span><strong className={styles.smallValue}>{state.institution}</strong></div><div><span>Open tasks</span><strong>{state.requests.length}</strong></div><div><span>Execution</span><strong className={styles.smallValue}>{state.executionStatus}</strong></div></section>{state.requests.length === 0 ? <div className={styles.empty}><h2>No institutional tasks yet</h2><p>A case appears here only after verification, completeness review, workflow approval, and activation.</p><Link href="/workflow-governance/cases">Return to officer case queue</Link></div> : <div className={styles.list}>{state.requests.map((request) => <article className={styles.card} key={request.stageId}><div className={styles.cardBody}><p className={styles.kicker}>Assigned review</p><h2>{request.code.replaceAll("_", " ")}</h2><p className={styles.taskState}>Status: <strong>{request.status}</strong></p></div><Link className={styles.taskLink} href={request.href}>Open task <span aria-hidden="true">→</span></Link></article>)}</div>}</>}
    {commissioner && <section className={styles.secondarySection}><h2>Rejection reports</h2>{rejections?.length === 0 ? <p>No rejected cases are assigned to you.</p> : rejections?.map((id) => <p key={id}>A rejected workflow is ready for Commissioner review.</p>)}</section>}
  </PageLayout>;
}
