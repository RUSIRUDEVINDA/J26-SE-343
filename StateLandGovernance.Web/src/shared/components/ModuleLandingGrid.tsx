"use client";

import Link from "next/link";
import {
  ArrowRight,
  Building2,
  FolderOpen,
  Landmark,
  Map,
  Scale,
} from "lucide-react";
import { useEffect, useState } from "react";
import { readDevelopmentSession } from "@/lib/developmentSession";
import { canShowGovernanceNavigation } from "@/modules/component-04/services/postLogin";
import {
  moduleLandingLinks,
  type ModuleLandingLink,
} from "@/shared/constants/navigation";
import styles from "./ModuleLanding.module.css";

function cardAccentClass(id: string): string {
  switch (id) {
    case "component-01":
      return styles.cardLand;
    case "component-02":
      return styles.cardFinance;
    case "lease-file-workspace":
      return styles.cardLease;
    case "component-03":
      return styles.cardWorkflow;
    case "component-04":
      return styles.cardGovernance;
    default:
      return "";
  }
}

function ModuleIcon({ id }: { id: string }) {
  const size = 20;
  const stroke = 2;
  switch (id) {
    case "component-01":
      return <Map size={size} strokeWidth={stroke} aria-hidden />;
    case "component-02":
      return <Building2 size={size} strokeWidth={stroke} aria-hidden />;
    case "lease-file-workspace":
      return <FolderOpen size={size} strokeWidth={stroke} aria-hidden />;
    case "component-03":
      return <Landmark size={size} strokeWidth={stroke} aria-hidden />;
    case "component-04":
      return <Scale size={size} strokeWidth={stroke} aria-hidden />;
    default:
      return <Map size={size} strokeWidth={stroke} aria-hidden />;
  }
}

function CardBody({
  module,
  disabled,
}: {
  module: ModuleLandingLink;
  disabled?: boolean;
}) {
  return (
    <>
      <div className={styles.cardTop}>
        <div className={styles.iconWrap}>
          <ModuleIcon id={module.id} />
        </div>
      </div>
      <h2 className={styles.cardTitle}>{module.title}</h2>
      <p className={styles.cardDescription}>{module.description}</p>
      {module.highlights && module.highlights.length > 0 ? (
        <div className={styles.chipRow}>
          {module.highlights.map((tag) => (
            <span key={tag} className={styles.chip}>
              {tag}
            </span>
          ))}
        </div>
      ) : null}
      <div className={styles.cardFooter}>
        <span>{disabled ? "Unavailable" : "Open module"}</span>
        {!disabled ? (
          <span className={styles.arrow} aria-hidden>
            <ArrowRight size={16} strokeWidth={2.25} />
          </span>
        ) : null}
      </div>
    </>
  );
}

function ModuleCard({ module }: { module: ModuleLandingLink }) {
  const accent = cardAccentClass(module.id);

  if (!module.available) {
    return (
      <div
        className={`${styles.card} ${styles.cardDisabled} ${accent}`}
        aria-disabled
      >
        <CardBody module={module} disabled />
      </div>
    );
  }

  return (
    <Link href={module.href} className={`${styles.card} ${accent}`}>
      <CardBody module={module} />
    </Link>
  );
}

export function ModuleLandingGrid() {
  const [hideGovernance, setHideGovernance] = useState(false);

  useEffect(() => {
    const refresh = () => {
      const user = readDevelopmentSession()?.user;
      setHideGovernance(Boolean(user && !canShowGovernanceNavigation(user)));
    };
    refresh();
    window.addEventListener("development-session-changed", refresh);
    return () =>
      window.removeEventListener("development-session-changed", refresh);
  }, []);

  const modules = moduleLandingLinks.filter(
    (module) => !(module.id === "component-04" && hideGovernance),
  );

  return (
    <div className={styles.grid}>
      {modules.map((module) => (
        <ModuleCard key={module.id} module={module} />
      ))}
    </div>
  );
}