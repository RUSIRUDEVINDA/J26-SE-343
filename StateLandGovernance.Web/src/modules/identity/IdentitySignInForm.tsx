"use client";

import { useState } from "react";
import { PageLayout } from "@/shared/components/PageLayout";
import styles from "@/app/sign-in/sign-in.module.css";
import { safeReturnPath } from "./guard";
import { identityMode } from "./identityMode";
import { identityClient } from "./session";

export function IdentitySignInForm() {
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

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
          <h1>Sign in</h1>
          <p>Enter your username and password to access your workspace. Accounts are created by your administrator.</p>
          {error && <p role="alert">{error}</p>}
          <form onSubmit={submit}>
            <p>
              <label>
                Username{" "}
                <input name="username" autoComplete="username" value={username} onChange={(e) => setUsername(e.target.value)} required />
              </label>
            </p>
            <p>
              <label>
                Password{" "}
                <input name="password" type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
              </label>
            </p>
            <button disabled={busy} type="submit">{busy ? "Signing in..." : "Sign in"}</button>
          </form>
          {identityMode() === "dual" && (
            <p><a href="/sign-in?legacy=1">Use the development sign-in</a></p>
          )}
        </div>
      </section>
    </PageLayout>
  );
}
