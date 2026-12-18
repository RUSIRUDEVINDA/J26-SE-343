import { Button } from "@/shared/components/Button";
import type { RecommendationSearchTransparencyResponse } from "../types/landIntelligence";
import styles from "./RecommendationAssessmentPanel.module.css";

export type RecommendationAssessmentPanelProps = {
  candidateCount?: number;
  resultCount?: number;
  transparency?: RecommendationSearchTransparencyResponse | null;
};

export function RecommendationAssessmentPanel({
  candidateCount,
  resultCount,
  transparency,
}: RecommendationAssessmentPanelProps = {}) {
  const showCounts =
    candidateCount !== undefined || resultCount !== undefined;
  const hasTransparency =
    transparency != null &&
    (transparency.appliedFilters.length > 0 ||
      transparency.filterStages.length > 0 ||
      transparency.unavailableCriteria.length > 0 ||
      transparency.candidateCountBeforeFilters > 0);

  return (
    <aside className={styles.panel} aria-labelledby="assessment-panel-title">
      <h2 id="assessment-panel-title" className={styles.title}>
        Scoring &amp; status
      </h2>

      {showCounts ? (
        <section className={styles.section} aria-label="Search pool summary">
          <h3 className={styles.sectionTitle}>Search pool</h3>
          <p className={styles.copy}>
            {candidateCount != null ? (
              <>
                <strong>{candidateCount.toLocaleString("en-LK")}</strong> parcels
                evaluated as candidates.
              </>
            ) : null}
            {candidateCount != null && resultCount != null ? " " : null}
            {resultCount != null ? (
              <>
                <strong>{resultCount.toLocaleString("en-LK")}</strong> shown in
                this ranked list.
              </>
            ) : null}
          </p>
        </section>
      ) : null}

      {hasTransparency ? (
        <section className={styles.section} aria-label="Filtering transparency">
          <h3 className={styles.sectionTitle}>How results were narrowed</h3>
          {transparency.candidateCountBeforeFilters > 0 ||
          transparency.candidateCountAfterFilters > 0 ? (
            <p className={styles.copy}>
              Candidates: {transparency.candidateCountBeforeFilters.toLocaleString("en-LK")}{" "}
              before filters →{" "}
              {transparency.candidateCountAfterFilters.toLocaleString("en-LK")} after
              filters.
            </p>
          ) : null}
          {transparency.appliedFilters.length > 0 ? (
            <>
              <p className={styles.copy}>Applied filters:</p>
              <ul className={styles.bullets}>
                {transparency.appliedFilters.map((label) => (
                  <li key={label}>{label}</li>
                ))}
              </ul>
            </>
          ) : null}
          {transparency.filterStages.length > 0 ? (
            <ul className={styles.stages}>
              {transparency.filterStages.map((stage) => (
                <li key={stage.name}>
                  <span className={styles.stageCount}>
                    {stage.candidateCount.toLocaleString("en-LK")}
                  </span>
                  <span>
                    <strong>{stage.name}</strong>
                    {stage.description ? ` — ${stage.description}` : ""}
                  </span>
                </li>
              ))}
            </ul>
          ) : null}
          {transparency.unavailableCriteria.length > 0 ? (
            <>
              <p className={styles.copy}>Not assessed (missing data):</p>
              <ul className={styles.bullets}>
                {transparency.unavailableCriteria.map((item) => (
                  <li key={item.key}>
                    <strong>{item.key}</strong>: {item.reason}
                  </li>
                ))}
              </ul>
            </>
          ) : null}
        </section>
      ) : null}

      <section className={styles.section}>
        <h3 className={styles.sectionTitle}>Match score</h3>
        <p className={styles.copy}>
          Weighted 0–100 summary of criteria that were actually assessed for
          each parcel. Unassessed items do not contribute weight and cannot
          inflate the score.
        </p>
      </section>

      <section className={styles.section}>
        <h3 className={styles.sectionTitle}>Status legend</h3>
        <ul className={styles.legend}>
          <li>
            <span className={`${styles.swatch} ${styles.recommended}`} aria-hidden />
            <div>
              <strong>Recommended</strong>
              <p>Higher match across assessed criteria; review evidence before any decision.</p>
            </div>
          </li>
          <li>
            <span className={`${styles.swatch} ${styles.needsReview}`} aria-hidden />
            <div>
              <strong>Needs review</strong>
              <p>Mid/lower match or unmet criteria; inspect failed and not-assessed items.</p>
            </div>
          </li>
          <li>
            <span className={`${styles.swatch} ${styles.hardRejected}`} aria-hidden />
            <div>
              <strong>Hard constraint rejected</strong>
              <p>Blocked by a configured hard restriction; score set to zero.</p>
            </div>
          </li>
        </ul>
      </section>

      <div className={styles.actions}>
        <Button href="/land-intelligence/find-suitable-land" variant="secondary">
          Edit search
        </Button>
      </div>
    </aside>
  );
}