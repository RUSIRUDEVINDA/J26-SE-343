"use client";

import type { ReactNode } from "react";
import { LeaseFileWorkspaceProvider } from "../context/LeaseFileWorkspaceContext";
import { LeaseFileWorkspaceLayout } from "./LeaseFileWorkspaceLayout";

export function LeaseFileWorkspaceShell({ children }: { children: ReactNode }) {
  return (
    <LeaseFileWorkspaceProvider>
      <LeaseFileWorkspaceLayout>{children}</LeaseFileWorkspaceLayout>
    </LeaseFileWorkspaceProvider>
  );
}