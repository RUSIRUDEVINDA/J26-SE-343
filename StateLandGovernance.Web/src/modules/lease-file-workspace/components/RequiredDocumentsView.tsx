"use client";

import { useEffect, useMemo, useState } from "react";
import { Button } from "@/shared/components/Button";
import { useRouter } from "next/navigation";
import { ActiveLeaseFileBar } from "./ActiveLeaseFileBar";
import { WorkflowContinueBar } from "./WorkflowContinueBar";
import { useLeaseFileWorkspace } from "../context/LeaseFileWorkspaceContext";
import { nextWorkflowStep } from "../data/leaseWorkflow";
import {
  CHECKLIST_SECTION_TITLES,
  LOCATION_TABS,
  SUPPORTING_CERTIFICATE_ITEMS,
  getChecklistForPurpose,
  type ChecklistItem,
  type LocationTabId,
} from "../data/documentChecklists";
import { DISTRICT_OPTIONS, DS_OPTIONS } from "../data/mockLeaseFiles";
import styles from "./RequiredDocumentsView.module.css";

export function RequiredDocumentsView() {
  const router = useRouter();
  const {
    selectedRecord,
    purpose,
    apiPersistence,
    fileSession,
    setAccessChecked,
    setIncludeChecked,
    intakeEssentialsComplete,
    completeIntakeAndContinue,
    isStepComplete,
  } = useLeaseFileWorkspace();
  const intakeItems = useMemo(
    () => getChecklistForPurpose(purpose),
    [purpose],
  );

  const accessChecked = fileSession.accessChecked;
  const includeChecked = fileSession.includeChecked;

  const [activeTab, setActiveTab] = useState<LocationTabId>("documents");
  const [district, setDistrict] = useState("Colombo");
  const [ds, setDs] = useState("Kolonnawa");
  const [gn, setGn] = useState("Wadulla");

  useEffect(() => {
    if (selectedRecord) {
      setDistrict(selectedRecord.district);
      setDs(selectedRecord.divisionalSecretariat);
      setGn(selectedRecord.gnDivision);
    }
  }, [selectedRecord]);

  const dsChoices = DS_OPTIONS[district] ?? [];

  return (
    <div className={styles.pageWrap}>
      <ActiveLeaseFileBar />
      <div className={styles.shell}>
        <section
          className={styles.panel}
          aria-labelledby="required-docs-checklist-title"
        >
          <h2 id="required-docs-checklist-title" className={styles.panelHeading}>
            Required documents
          </h2>
          <p className={styles.panelLead}>
            Tick items received on the DS file.
            {apiPersistence
              ? " Changes sync to the server."
              : " Saved in this browser only when the API is offline."}
          </p>

          <div className={styles.section}>
            <h3 className={styles.panelTitle}>
              1 — {CHECKLIST_SECTION_TITLES.intake}
            </h3>
            <ul className={styles.list}>
              {intakeItems.map((item, index) => (
                <li key={item.id} className={styles.listItem}>
                  <ChecklistRow
                    index={index + 1}
                    item={item}
                    checked={accessChecked[item.id] ?? false}
                    onChange={(checked) => setAccessChecked(item.id, checked)}
                  />
                </li>
              ))}
            </ul>
          </div>

          <div className={styles.section}>
            <h3 className={styles.panelTitle}>
              2 — {CHECKLIST_SECTION_TITLES.supporting}
            </h3>
            <ul className={styles.list}>
              {SUPPORTING_CERTIFICATE_ITEMS.map((item, index) => (
                <li key={item.id} className={styles.listItem}>
                  <ChecklistRow
                    item={item}
                    checked={includeChecked[item.id] ?? false}
                    onChange={(checked) => setIncludeChecked(item.id, checked)}
                    showIndex={index + 1}
                  />
                </li>
              ))}
            </ul>
          </div>
        </section>

        <section className={styles.panel} aria-label="Intake status and location">
          <h2 className={styles.panelHeading}>Review</h2>
          <TabBar activeTab={activeTab} onSelect={setActiveTab} />
          <div className={styles.tabPanel}>
            {activeTab === "documents" ? (
              <IntakeSummary
                intakeItems={intakeItems}
                accessChecked={accessChecked}
                includeChecked={includeChecked}
                intakeEssentialsComplete={intakeEssentialsComplete}
                intakeStepDone={isStepComplete("required-documents")}
                onConfirmContinue={() => {
                  if (completeIntakeAndContinue()) {
                    const next = nextWorkflowStep("required-documents");
                    if (next) {
                      router.push(next.href);
                    }
                  }
                }}
              />
            ) : null}
            {activeTab === "district" ? (
              <LocationField
                id="doc-district"
                label="District"
                value={district}
                onChange={(value) => {
                  setDistrict(value);
                  const nextDs = DS_OPTIONS[value]?.[0] ?? "";
                  setDs(nextDs);
                }}
                options={DISTRICT_OPTIONS.map((d) => ({ value: d, label: d }))}
                hint={
                  <>
                    File district: <strong>{district}</strong>
                  </>
                }
              />
            ) : null}
            {activeTab === "ds" ? (
              <LocationField
                id="doc-ds"
                label="Divisional Secretariat"
                value={ds}
                onChange={setDs}
                options={dsChoices.map((name) => ({
                  value: name,
                  label: name,
                }))}
              />
            ) : null}
            {activeTab === "gn" ? (
              <LocationField
                id="doc-gn"
                label="GN division"
                value={gn}
                onChange={setGn}
                options={[
                  { value: "Wadulla", label: "Wadulla" },
                  { value: "Kochchikade", label: "Kochchikade" },
                  { value: "Kotikawatta", label: "Kotikawatta" },
                ]}
              />
            ) : null}
          </div>
        </section>
      </div>
      <WorkflowContinueBar stepId="required-documents" />
    </div>
  );
}

function ChecklistRow({
  item,
  checked,
  onChange,
  index,
  showIndex,
}: {
  item: ChecklistItem;
  checked: boolean;
  onChange: (checked: boolean) => void;
  index?: number;
  showIndex?: number;
}) {
  const prefix = index ?? showIndex;

  return (
    <label className={styles.checkRow}>
      <input
        type="checkbox"
        className={styles.checkInput}
        checked={checked}
        onChange={(e) => onChange(e.target.checked)}
      />
      <span className={styles.checkBody}>
        <span className={styles.checkLabel}>
          {prefix != null ? `${prefix}. ` : ""}
          {item.label}
        </span>
        {item.essential || item.optional ? (
          <span className={styles.checkMeta}>
            {item.essential ? (
              <span className={styles.badge}>Essential</span>
            ) : null}
            {item.optional ? (
              <span className={styles.badgeOptional}>If applicable</span>
            ) : null}
          </span>
        ) : null}
      </span>
    </label>
  );
}

function IntakeSummary({
  intakeItems,
  accessChecked,
  includeChecked,
  intakeEssentialsComplete,
  intakeStepDone,
  onConfirmContinue,
}: {
  intakeItems: ChecklistItem[];
  accessChecked: Record<string, boolean>;
  includeChecked: Record<string, boolean>;
  intakeEssentialsComplete: boolean;
  intakeStepDone: boolean;
  onConfirmContinue: () => void;
}) {
  const essential = intakeItems.filter((i) => i.essential);
  const essentialDone = essential.filter((i) => accessChecked[i.id]).length;
  const optionalApplicable = intakeItems.filter((i) => i.optional);
  const optionalDone = optionalApplicable.filter(
    (i) => accessChecked[i.id],
  ).length;
  const missingEssential = essential.filter((i) => !accessChecked[i.id]);
  const supportingDone = SUPPORTING_CERTIFICATE_ITEMS.filter(
    (i) => includeChecked[i.id],
  ).length;
  const intakePct =
    intakeItems.length === 0
      ? 0
      : Math.round(
          (intakeItems.filter((i) => accessChecked[i.id]).length /
            intakeItems.length) *
            100,
        );
  const intakeComplete = intakeEssentialsComplete;

  return (
    <div className={styles.summary}>
      <div className={styles.progressBlock} aria-label="Intake progress">
        <div className={styles.progressHeader}>
          <span className={styles.progressLabel}>Intake complete</span>
          <span className={styles.progressValue}>{intakePct}%</span>
        </div>
        <div
          className={styles.progressTrack}
          role="progressbar"
          aria-valuenow={intakePct}
          aria-valuemin={0}
          aria-valuemax={100}
        >
          <div
            className={styles.progressFill}
            style={{ width: `${intakePct}%` }}
          />
        </div>
        <p className={styles.muted}>
          {essentialDone} of {essential.length} essential items received
          {intakeComplete ? (
            <span className={styles.statusOk}> — ready for DS review</span>
          ) : (
            <span className={styles.statusPending}> — incomplete</span>
          )}
        </p>
      </div>

      {missingEssential.length > 0 ? (
        <div className={styles.summaryBlock}>
          <h3 className={styles.summaryTitle}>Missing essential</h3>
          <ul className={styles.summaryList}>
            {missingEssential.map((item) => (
              <li key={item.id}>{item.label}</li>
            ))}
          </ul>
        </div>
      ) : (
        <p className={styles.summaryOk}>All essential intake documents marked.</p>
      )}

      {optionalApplicable.length > 0 ? (
        <p className={styles.muted}>
          If applicable: {optionalDone} of {optionalApplicable.length} optional
          intake items marked.
        </p>
      ) : null}

      <p className={styles.muted}>
        Supporting certificates: {supportingDone} of{" "}
        {SUPPORTING_CERTIFICATE_ITEMS.length} marked (heirs / succession when
        needed).
      </p>

      {intakeStepDone ? (
        <p className={styles.summaryOk}>
          Intake confirmed — proceed with agency clearance below or from the
          workflow bar.
        </p>
      ) : intakeComplete ? (
        <div className={styles.summaryAction}>
          <Button type="button" variant="primary" onClick={onConfirmContinue}>
            Confirm intake → agency clearance
          </Button>
        </div>
      ) : null}
    </div>
  );
}

function LocationField({
  id,
  label,
  value,
  onChange,
  options,
  hint,
}: {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  options: { value: string; label: string }[];
  hint?: import("react").ReactNode;
}) {
  return (
    <div className={styles.field}>
      <label htmlFor={id}>{label}</label>
      <select
        id={id}
        className={styles.select}
        value={value}
        onChange={(e) => onChange(e.target.value)}
      >
        {options.map((opt) => (
          <option key={opt.value} value={opt.value}>
            {opt.label}
          </option>
        ))}
      </select>
      {hint ? <p className={styles.muted}>{hint}</p> : null}
    </div>
  );
}

function TabBar({
  activeTab,
  onSelect,
}: {
  activeTab: LocationTabId;
  onSelect: (tab: LocationTabId) => void;
}) {
  return (
    <div className={styles.tabBar} role="tablist" aria-label="Review context">
      {LOCATION_TABS.map((tab) => (
        <button
          key={tab.id}
          type="button"
          role="tab"
          aria-selected={activeTab === tab.id}
          className={
            activeTab === tab.id
              ? `${styles.tab} ${styles.tabActive}`
              : styles.tab
          }
          onClick={() => onSelect(tab.id)}
        >
          {tab.label}
        </button>
      ))}
    </div>
  );
}