"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { PageLayout } from "@/shared/components/PageLayout";
import styles from "@/app/sign-in/sign-in.module.css";
import { safeReturnPath } from "./guard";
import { identityMode } from "./identityMode";
import { identityClient } from "./session";

export function IdentitySignInForm() {
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    const params = new URLSearchParams(window.location.search);
    const email = params.get("email");
    if (email) setUsername(email);
    if (params.get("registered") === "1") {
      setNotice("Your account was created. Sign in with your email and password.");
    }
  }, []);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      const result = await identityClient().signIn(username.trim(), password);
      setPassword("");
      if (!result.ok) {
        setError(result.message);
        return;
      }
      const returnTo = safeReturnPath(new URLSearchParams(window.location.search).get("returnTo"));
      const destination = result.session.user.mustChangePassword
        ? "/identity/change-password"
        : returnTo ?? (result.session.user.home || "/");
      window.location.assign(destination);
    } finally {
      setBusy(false);
    }
  }

  return (
    <PageLayout showSidebar={false}>
      <section className={styles.background}>
        <div className={styles.card}>
          <span className={styles.badge}>STATE LAND GOVERNANCE</span>
          <h1 className={styles.title}>Sign in</h1>
          <p className={styles.subtitle}>
            Access the State Land Lease Information and Management System with your credentials.
          </p>
          {notice && (
            <p className={styles.success} role="status">
              {notice}
            </p>
          )}
          {error && (
            <p className={styles.errorAlert} role="alert">
              {error}
            </p>
          )}
          <form className={styles.form} onSubmit={submit}>
            <label className={styles.field}>
              <span className={styles.label}>Email or username</span>
              <input
                className={styles.input}
                name="username"
                autoComplete="username"
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                required
              />
            </label>
            <label className={styles.field}>
              <span className={styles.label}>Password</span>
              <input
                className={styles.input}
                name="password"
                type="password"
                autoComplete="current-password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                required
              />
            </label>
            <button className={styles.submit} disabled={busy} type="submit">
              {busy ? "Signing in…" : "Sign in"}
            </button>
          </form>
          <p className={styles.footerNote}>
            New applicant? <Link href="/identity/sign-up">Create an account</Link>. Government officers are
            provisioned by the commissioner.
          </p>
          {identityMode() === "dual" && (
            <p className={`${styles.footerNote} ${styles.secondaryLink}`}>
              <Link href="/sign-in?legacy=1">Use the development sign-in</Link>
            </p>
          )}
        </div>
      </section>
    </PageLayout>
  );
}