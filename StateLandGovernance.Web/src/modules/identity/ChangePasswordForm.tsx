"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { PageLayout } from "@/shared/components/PageLayout";
import { MAIN_MENU_PATH } from "@/shared/constants/navigation";
import styles from "@/app/sign-in/sign-in.module.css";
import { identityClient } from "./session";

export function ChangePasswordForm() {
  const router = useRouter();
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [again, setAgain] = useState("");
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    if (busy) return;
    if (next !== again) {
      setMessage("The new passwords do not match.");
      return;
    }
    setBusy(true);
    setMessage("");
    try {
      const result = await identityClient().changePassword(current, next);
      setCurrent("");
      setNext("");
      setAgain("");
      if (result.ok) {
        router.replace(home);
        return;
      } else {
        setMessage(result.message);
      }
    } finally {
      setBusy(false);
    }
  }

  const home = MAIN_MENU_PATH;

  return (
    <PageLayout showSidebar={false}>
      <section className={styles.background}>
        <div className={styles.card}>
          <span className={styles.badge}>STATE LAND GOVERNANCE</span>
          <h1 className={styles.title}>Change password</h1>
          <p className={styles.subtitle}>Choose a new password for your account. You will stay signed in on this device.</p>
          {message && (
            <p className={styles.errorAlert} role="alert">
              {message}
            </p>
          )}
          <form className={styles.form} onSubmit={submit}>
            <label className={styles.field}>
              <span className={styles.label}>Current password</span>
              <input
                className={styles.input}
                type="password"
                autoComplete="current-password"
                value={current}
                onChange={(e) => setCurrent(e.target.value)}
                required
              />
            </label>
            <label className={styles.field}>
              <span className={styles.label}>New password</span>
              <input
                className={styles.input}
                type="password"
                autoComplete="new-password"
                value={next}
                onChange={(e) => setNext(e.target.value)}
                required
              />
            </label>
            <label className={styles.field}>
              <span className={styles.label}>Repeat new password</span>
              <input
                className={styles.input}
                type="password"
                autoComplete="new-password"
                value={again}
                onChange={(e) => setAgain(e.target.value)}
                required
              />
            </label>
            <div className={styles.formActions}>
              <button className={styles.submit} disabled={busy} type="submit">
                {busy ? "Saving…" : "Change password"}
              </button>
              <button className={styles.outlineBtn} type="button" onClick={() => router.push(home)}>
                Back
              </button>
            </div>
          </form>
        </div>
      </section>
    </PageLayout>
  );
}