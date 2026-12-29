"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { PageLayout } from "@/shared/components/PageLayout";
import styles from "@/app/sign-in/sign-in.module.css";
import { identityClient } from "./session";

export function ChangePasswordForm() {
  const router = useRouter();
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [again, setAgain] = useState("");
  const [message, setMessage] = useState("");
  const [done, setDone] = useState(false);
  const [busy, setBusy] = useState(false);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    if (busy) return;
    if (next !== again) {
      setDone(false);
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
        setDone(true);
        setMessage("Your password has been changed. Other devices have been signed out.");
      } else {
        setDone(false);
        setMessage(result.message);
      }
    } finally {
      setBusy(false);
    }
  }

  const home = identityClient().current()?.user.home || "/";

  return (
    <PageLayout showSidebar={false}>
      <section className={styles.background}>
        <div className={styles.card}>
          <span className={styles.badge}>STATE LAND GOVERNANCE</span>
          <h1 className={styles.title}>Change password</h1>
          <p className={styles.subtitle}>Choose a new password for your account. You will stay signed in on this device.</p>
          {message && (
            <p className={done ? styles.success : styles.errorAlert} role={done ? "status" : "alert"}>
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