"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import { getResearchDemoConfig } from "@/modules/component-01-land-intelligence/services/researchDemoApi";
import {
  applicantWorkflowNavItems,
  authorityLeaseInterestQueueNavItem,
  component01NavItems,
  LAND_INTELLIGENCE_BASE,
  officerLeaseInterestLookupNavItem,
  officerLeaseInterestQueueNavItem,
  dsOfficerWorkflowNavItems,
  WORKFLOW_GOVERNANCE_BASE,
  type NavItem,
} from "@/shared/constants/navigation";
import { readDevelopmentSession } from "@/lib/developmentSession";
import styles from "./Sidebar.module.css";

function isActive(pathname: string, href: string, basePath: string): boolean {
  if (href === basePath) {
    return pathname === href;
  }
  if (href.endsWith("/parcels")) {
    return (
      pathname === href ||
      pathname.startsWith(`${href}/`) ||
      pathname.startsWith(`${LAND_INTELLIGENCE_BASE}/parcel-intelligence`)
    );
  }
  return pathname === href || pathname.startsWith(`${href}/`);
}

export function Sidebar({
  items = component01NavItems,
  label = "Land Intelligence navigation",
  basePath = LAND_INTELLIGENCE_BASE,
  compactMobile = false,
}: {
  items?: NavItem[];
  label?: string;
  basePath?: string;
  compactMobile?: boolean;
}) {
  const pathname = usePathname();
  const [officerLookupEnabled, setOfficerLookupEnabled] = useState(false);
  const [authorityReviewEnabled, setAuthorityReviewEnabled] = useState(false);
  const [workflowRole, setWorkflowRole] = useState<string | null>(null);
  const isLandIntelligenceNav = basePath === LAND_INTELLIGENCE_BASE;

  useEffect(() => {
    if (!isLandIntelligenceNav) {
      return;
    }
    let cancelled = false;
    void getResearchDemoConfig()
      .then((config) => {
        if (!cancelled) {
          setOfficerLookupEnabled(config.officerLeaseInterestNicLookupEnabled);
          setAuthorityReviewEnabled(
            Boolean(config.authorityLeaseInterestReviewEnabled),
          );
        }
      })
      .catch(() => {
        if (!cancelled) {
          setOfficerLookupEnabled(false);
          setAuthorityReviewEnabled(false);
        }
      });
    return () => {
      cancelled = true;
    };
  }, [isLandIntelligenceNav]);

  useEffect(() => {
    if (basePath !== WORKFLOW_GOVERNANCE_BASE) return;
    const refresh = () => {
      const user = readDevelopmentSession()?.user;
      if (!user) {
        setWorkflowRole(null);
        return;
      }
      if (!user.institution) {
        setWorkflowRole("Applicant");
        return;
      }
      setWorkflowRole("DS Officer");
    };
    refresh();
    const onSessionChanged = () => refresh();
    window.addEventListener("development-session-changed", onSessionChanged);
    return () => window.removeEventListener("development-session-changed", onSessionChanged);
  }, [basePath]);

  const navItems = useMemo((): NavItem[] => {
    if (basePath === WORKFLOW_GOVERNANCE_BASE) {
      if (workflowRole === "Applicant" || (!workflowRole && pathname.includes("/applicant/"))) return applicantWorkflowNavItems;
      if (workflowRole === "DS Officer") return dsOfficerWorkflowNavItems;
      // Do not render the generic workflow links while a local session is being
      // resolved. That was the one-second, wrong-navigation flash on sign-out.
      return [];
    }
    if (!isLandIntelligenceNav) {
      return items;
    }
    const extras: NavItem[] = [];
    if (officerLookupEnabled) {
      if (!items.some((item) => item.href === officerLeaseInterestQueueNavItem.href)) {
        extras.push(officerLeaseInterestQueueNavItem, officerLeaseInterestLookupNavItem);
      }
    }
    if (
      authorityReviewEnabled &&
      !items.some((item) => item.href === authorityLeaseInterestQueueNavItem.href)
    ) {
      extras.push(authorityLeaseInterestQueueNavItem);
    }
    return extras.length ? [...items, ...extras] : items;
  }, [items, basePath, pathname, workflowRole, isLandIntelligenceNav, officerLookupEnabled, authorityReviewEnabled]);

  return (
    <aside
      className={`${styles.sidebar} ${compactMobile ? styles.compactMobile : ""}`}
      aria-label={label}
    >
      {basePath === WORKFLOW_GOVERNANCE_BASE && <div className={styles.context}>
        <span>{workflowRole === "Applicant" || (!workflowRole && pathname.includes("/applicant/")) ? "Applicant workspace" : "DS officer workspace"}</span>
        <strong>{workflowRole === "Applicant" || (!workflowRole && pathname.includes("/applicant/")) ? "Your applications" : "Incoming proposals"}</strong>
      </div>}
      <nav className={styles.nav}>
        {navItems.map((item) => {
          const active = isActive(pathname, item.href, basePath);
          const className = [
            styles.link,
            active ? styles.active : styles.inactive,
            item.primary && !active ? styles.primaryAction : "",
          ]
            .filter(Boolean)
            .join(" ");

          return (
            <Link
              key={item.label}
              href={item.href}
              className={className}
              aria-current={active ? "page" : undefined}
            >
              <span className={styles.icon} aria-hidden="true">
                {item.icon}
              </span>
              <span className={styles.label}>{item.label}</span>
            </Link>
          );
        })}
      </nav>
    </aside>
  );
}
