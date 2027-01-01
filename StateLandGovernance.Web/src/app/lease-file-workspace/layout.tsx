import type { ReactNode } from "react";
import { LeaseFileWorkspaceShell } from "@/modules/lease-file-workspace/components/LeaseFileWorkspaceShell";

export default function LeaseFileWorkspaceRootLayout({
  children,
}: {
  children: ReactNode;
}) {
  return <LeaseFileWorkspaceShell>{children}</LeaseFileWorkspaceShell>;
}