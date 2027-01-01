import { redirect } from "next/navigation";
import { LEASE_FILE_WORKSPACE_BASE } from "@/shared/constants/navigation";

export default function LeaseFileWorkspaceHomePage() {
  redirect(`${LEASE_FILE_WORKSPACE_BASE}/file-search`);
}