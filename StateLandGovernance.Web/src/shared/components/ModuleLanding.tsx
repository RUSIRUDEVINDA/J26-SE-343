import { ModuleLandingGrid } from "./ModuleLandingGrid";
import styles from "./ModuleLanding.module.css";

export function ModuleLanding() {
  return (
    <div className={styles.shell}>
      <section aria-labelledby="module-landing-section-title">
        <div className={styles.sectionHeader}>
          <h2 id="module-landing-section-title" className={styles.sectionTitle}>
            Platform modules
          </h2>
          <p className={styles.sectionHint}>
            Select a card to open the module home.
          </p>
        </div>
        <ModuleLandingGrid />
      </section>
    </div>
  );
}