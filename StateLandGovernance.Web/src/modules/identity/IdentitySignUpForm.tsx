"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { PageLayout } from "@/shared/components/PageLayout";
import styles from "@/app/sign-in/sign-in.module.css";
import { identityClient } from "./session";

export function IdentitySignUpForm() {
  const router = useRouter();
  const [email, setEmail] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setError("");
    const result = await identityClient().signUp(email.trim(), password, displayName.trim() || email.trim());
    setBusy(false);
    if (!result.ok) {
      setError(result.message);
      return;
    }
    const params = new URLSearchParams({ registered: "1", email: email.trim() });
    router.push(`/sign-in?${params.toString()}`);
  }

  return (
    <PageLayout showSidebar={false}>
      <section className={styles.background}>
        <div className={styles.card}>
          <span className={styles.badge}>STATE LAND GOVERNANCE</span>
          <h1 className={styles.title}>Create applicant account</h1>
          <p className={styles.subtitle}>
            Register with your email address. You will sign in on the next screen with the same email and password.
          </p>
          {error && (
            <p className={styles.errorAlert} role="alert">
              {error}
            </p>
          )}
          <form className={styles.form} onSubmit={submit}>
            <label className={styles.field}>
              <span className={styles.label}>Email</span>
              <input
                className={styles.input}
                type="email"
                autoComplete="email"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                required
              />
            </label>
            <label className={styles.field}>
              <span className={styles.label}>Display name</span>
              <input
                className={styles.input}
                value={displayName}
                onChange={(e) => setDisplayName(e.target.value)}
                placeholder="Optional — defaults to your email"
              />
            </label>
            <label className={styles.field}>
              <span className={styles.label}>Password</span>
              <input
                className={styles.input}
                type="password"
                autoComplete="new-password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                required
              />
            </label>
            <button className={styles.submit} disabled={busy} type="submit">
              {busy ? "Creating account…" : "Create account"}
            </button>
          </form>
          <p className={styles.footerNote}>
            Already registered? <Link href="/sign-in">Sign in</Link>
          </p>
        </div>
      </section>
    </PageLayout>
  );
}