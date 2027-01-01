"use client";

import { useEffect, useState } from "react";
import { developmentEnabled, signInToPlatform } from "@/lib/developmentSession";
import { applicantComplaintReturn } from "@/modules/component-04/services/applicantComplaintReturn";
import { c4PostLoginPath } from "@/modules/component-04/services/postLogin";
import { PageLayout } from "@/shared/components/PageLayout";
import styles from "./sign-in.module.css";
import landing from "./landing.module.css";
import { IdentitySignInForm } from "@/modules/identity/IdentitySignInForm";
import { identityMode } from "@/modules/identity/identityMode";

function LegacySignInPage() {
  const [available, setAvailable] = useState<boolean>();
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    void developmentEnabled().then(setAvailable);
  }, []);

  return (
    <PageLayout showSidebar={false}>
      <section className={landing.stage}>
        <div className={landing.mural} aria-hidden="true">
          <div className={landing.petals} />
          <div className={landing.creeper} />
          <div className={landing.scene} />
          <div className={landing.creeper} />
          <div className={landing.petalsDown} />
        </div>
        <div className={landing.panel}>
          <div className={landing.inner}>
            <h1>Sign in</h1>
            <p className={landing.intro}>Enter your username and password to access your workspace.</p>
            {available === false && (
              <p role="alert" className={styles.alert}>
                Sign-in is currently unavailable. Please try again or contact your
                administrator.
              </p>
            )}
            {error && <p role="alert" className={styles.alert}>{error}</p>}
            <form
              className={styles.form}
              onSubmit={async (e) => {
                e.preventDefault();
                setBusy(true);
                setError("");
                try {
                  let destination = "/";
                  const session = await signInToPlatform(
                    username,
                    password,
                    (path) => {
                      destination = path;
                    },
                  );
                  const bridge = await fetch("/api/c4-session", {
                    method: "POST",
                    headers: {
                      Authorization: `Bearer ${session.accessToken}`,
                    },
                  });
                  if (!bridge.ok) {
                    throw new Error(
                      "Server route authentication is unavailable. Sign in again when the API is ready.",
                    );
                  }
                  window.location.assign(
                    applicantComplaintReturn(
                      session.user,
                      new URLSearchParams(window.location.search).get("returnTo"),
                    ) ?? c4PostLoginPath(session.user, destination),
                  );
                } catch(e){setError(e instanceof Error ? e.message : "Sign-in failed");
                } finally {
                  setBusy(false);
                }
              }}
            >
              <label className={styles.field}>
                <span className={styles.label}>Username</span>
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
              <button className={styles.submit} disabled={!available || busy} type="submit">
                {busy ? "Signing in..." : "Sign in"}
              </button>
            </form>
          </div>
        </div>
      </section>
    </PageLayout>
  );
}

export default function SignInPage() {
  const mode = identityMode();
  const [legacy, setLegacy] = useState(false);
  useEffect(() => {
    if (mode === "dual") setLegacy(new URLSearchParams(window.location.search).get("legacy") === "1");
  }, [mode]);
  if (mode === "standard" || (mode === "dual" && !legacy)) return <IdentitySignInForm />;
  return <LegacySignInPage />;
}
