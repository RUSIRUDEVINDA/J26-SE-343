"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import {
  readDevelopmentSession,
  type DevelopmentUser,
} from "@/lib/developmentSession";
import { canShowGovernanceNavigation } from "@/modules/component-04/services/postLogin";
import {
  applicantWorkflowNavItems,
  authorityLeaseInterestQueueNavItem,
  component01NavItems,
  dsOfficerWorkflowNavItems,
  LAND_INTELLIGENCE_BASE,
  officerLeaseInterestLookupNavItem,
  officerLeaseInterestQueueNavItem,
  officerLeaseInterestValuationQueueNavItem,
  WORKFLOW_GOVERNANCE_BASE,
  type NavItem,
} from "@/shared/constants/navigation";
import styles from "./Sidebar.module.css";

function isActive(
  pathname: string,
  href: string,
  basePath: string,
): boolean {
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
  appendResearchDemoNav = true,
}: {
  items?: NavItem[];
  label?: string;
  basePath?: string;
  compactMobile?: boolean;
  appendResearchDemoNav?: boolean;
}) {
  const pathname = usePathname();
  const [user, setUser] = useState<DevelopmentUser | null>(null);
  const isLandIntelligenceNav = basePath === LAND_INTELLIGENCE_BASE;

  useEffect(() => {
    const update = () => {
      setUser(readDevelopmentSession()?.user ?? null);
    };

    update();
    window.addEventListener("development-session-changed", update);

    return () => {
      window.removeEventListener("development-session-changed", update);
    };
  }, []);

  const isWorkflowApplicant =
    (user && !user.institution) || (!user && pathname.includes("/applicant/"));

  const navItems = useMemo((): NavItem[] => {
    if (basePath === WORKFLOW_GOVERNANCE_BASE) {
      if (isWorkflowApplicant) {
        return applicantWorkflowNavItems;
      }
      if (user?.institution) {
        return dsOfficerWorkflowNavItems;
      }
      return [];
    }

    if (!isLandIntelligenceNav || !appendResearchDemoNav) {
      return items;
    }

    const extras: NavItem[] = [
      officerLeaseInterestQueueNavItem,
      officerLeaseInterestValuationQueueNavItem,
      officerLeaseInterestLookupNavItem,
      authorityLeaseInterestQueueNavItem,
    ];

    const additionalItems = extras.filter(
      (extra, index) =>
        !items.some((item) => item.href === extra.href) &&
        extras.findIndex((item) => item.href === extra.href) === index,
    );

    return additionalItems.length ? [...items, ...additionalItems] : items;
  }, [
    items,
    basePath,
    isWorkflowApplicant,
    user,
    isLandIntelligenceNav,
    appendResearchDemoNav,
  ]);

  const visibleItems = useMemo(() => {
    return navItems.filter((item) => {
      if (
        item.href.startsWith("/component-04") &&
        !canShowGovernanceNavigation(user)
      ) {
        return false;
      }

      if (!user || !item.href.startsWith("/workflow-governance")) {
        return true;
      }

      if (!user.institution) {
        return item.href.includes("/applicant/");
      }

      if (
        user.institution === "DS" ||
        user.institution === "DEVELOPMENT_RESEARCH"
      ) {
        return (
          item.href.endsWith("/cases") ||
          item.href.endsWith("/ocr-demo") ||
          (user.institution === "DS" && item.href.endsWith("/assignments"))
        );
      }

      return (
        item.href.endsWith("/commissioner") &&
        user.institution === "COMMISSIONER"
      );
    });
  }, [navItems, user]);

  return (
    <aside
      className={`${styles.sidebar} ${
        compactMobile ? styles.compactMobile : ""
      }`}
      aria-label={label}
    >
      {basePath === WORKFLOW_GOVERNANCE_BASE && (
        <div className={styles.context}>
          <span>
            {isWorkflowApplicant
              ? "Applicant workspace"
              : "DS officer workspace"}
          </span>
          <strong>
            {isWorkflowApplicant ? "Your applications" : "Incoming proposals"}
          </strong>
        </div>
      )}
      <nav className={styles.nav}>
        {visibleItems.map((item) => {
          const active =
            isActive(pathname, item.href, basePath) &&
            (basePath !== "/component-04" ||
              !visibleItems.some(
                (other) =>
                  other.href.length > item.href.length &&
                  isActive(pathname, other.href, basePath),
              ));

          const emphasizePrimary =
            item.primary && !active && !isLandIntelligenceNav;

          const className = [
            styles.link,
            active ? styles.active : styles.inactive,
            emphasizePrimary ? styles.primaryAction : "",
          ]
            .filter(Boolean)
            .join(" ");

          return (
            <Link
              key={item.href}
              href={item.href}
              className={className}
              aria-current={active ? "page" : undefined}
            >
              {item.icon && (
                <span className={styles.icon} aria-hidden="true">
                  {item.icon}
                </span>
              )}
              <span className={styles.label}>{item.label}</span>
            </Link>
          );
        })}
      </nav>
    </aside>
  );
}