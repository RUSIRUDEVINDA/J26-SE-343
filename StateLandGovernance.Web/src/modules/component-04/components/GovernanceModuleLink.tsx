"use client";
import Link from "next/link";
import { useEffect, useState } from "react";
import { readDevelopmentSession } from "@/lib/developmentSession";
import { canShowGovernanceNavigation } from "../services/postLogin";

// Home-page card. Shown to signed-out visitors and non-applicant users;
// hidden only for applicants. Navigation only: /component-04 is still guarded
// by proxy.ts (sign-in redirect) and by the API.
export function GovernanceModuleLink() {
  const [visible, setVisible] = useState(true);
  useEffect(() => {
    const refresh = () => {
      const user = readDevelopmentSession()?.user;
      setVisible(!user || canShowGovernanceNavigation(user));
    };
    refresh();
    window.addEventListener("development-session-changed", refresh);
    return () =>
      window.removeEventListener("development-session-changed", refresh);
  }, []);
  return visible ? (
    <Link href="/component-04" className="landingCard">
      <h2>Governance Intelligence</h2>
      <p>Governance intelligence, conflict checks, and screening oversight.</p>
    </Link>
  ) : null;
}
