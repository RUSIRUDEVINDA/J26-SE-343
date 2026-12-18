import type { ReactNode } from "react";
import compact from "./CompactPresentation.module.css";
import { AppHeader } from "./AppHeader";
import { Sidebar } from "./Sidebar";
import styles from "./PageLayout.module.css";
import type { NavItem } from "@/shared/constants/navigation";

export function PageLayout({
  children,
  showSidebar = true,
  showDevelopmentSessionBar = true,
  headerActions,
  sessionBar,
  navigationItems,
  navigationLabel,
  navigationBasePath,
  navigationCompactMobile,
  appendResearchDemoNav = true,
  compactPresentation = false,
}: {
  children: ReactNode;
  showSidebar?: boolean;
  showDevelopmentSessionBar?: boolean;
  headerActions?: ReactNode;
  sessionBar?: ReactNode;
  navigationItems?: NavItem[];
  navigationLabel?: string;
  navigationBasePath?: string;
  navigationCompactMobile?: boolean;
  appendResearchDemoNav?: boolean;
  compactPresentation?: boolean;
}) {
  return (
    <div
      className={`${styles.shell} ${compactPresentation ? compact.surface : ""}`}
      data-workflow-governance={
        navigationBasePath === "/workflow-governance" ? "true" : undefined
      }
    >
      <AppHeader unifiedAccount />
      <div className={showSidebar ? styles.bodyWithSidebar : styles.body}>
        {showSidebar ? (
          <Sidebar
            items={navigationItems}
            label={navigationLabel}
            basePath={navigationBasePath}
            compactMobile={navigationCompactMobile}
            appendResearchDemoNav={appendResearchDemoNav}
          />
        ) : null}
        <main className={styles.main}>{children}</main>
      </div>
    </div>
  );
}

export function PageHeading({
  title,
  subtitle,
  action,
}: {
  title: string;
  subtitle?: string;
  action?: ReactNode;
}) {
  return (
    <div className={styles.headingRow}>
      <div>
        <h1 className={styles.pageTitle}>{title}</h1>
        {subtitle ? <p className={styles.pageSubtitle}>{subtitle}</p> : null}
      </div>
      {action ? <div className={styles.headingAction}>{action}</div> : null}
    </div>
  );
}