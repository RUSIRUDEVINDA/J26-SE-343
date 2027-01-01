import styles from "./StatePanels.module.css";

export function LoadingState({
  message = "Loading…",
  centered = false,
  showSpinner = true,
}: {
  message?: string;
  centered?: boolean;
  showSpinner?: boolean;
}) {
  const body = (
    <>
      {showSpinner ? <div className={styles.spinner} aria-hidden /> : null}
      {message ? <p className={styles.message}>{message}</p> : null}
    </>
  );

  if (centered) {
    return (
      <div className={styles.centeredWrap} role="status" aria-live="polite" aria-busy="true">
        {!message ? <span className="sr-only">Loading</span> : null}
        {body}
      </div>
    );
  }

  return (
    <div className={styles.panel} role="status" aria-live="polite" aria-busy="true">
      {body}
    </div>
  );
}
