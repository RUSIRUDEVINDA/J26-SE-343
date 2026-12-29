"use client";

import { useState, useSyncExternalStore } from "react";
import { useRouter } from "next/navigation";
import { canManageUsers } from "@/modules/identity/platformPermissions";
import { identityClient } from "@/modules/identity/session";
import { SignInLink } from "./SignInLink";
import styles from "./AppHeader.module.css";

export function IdentityHeaderActions() {
  const client = identityClient();
  const router = useRouter();
  const session = useSyncExternalStore(
    (listener) => client.subscribe(listener),
    () => client.current(),
    () => null,
  );
  const [busy, setBusy] = useState(false);

  if (!session) {
    return <SignInLink className={styles.signIn} />;
  }

  const manageUsers = canManageUsers(session.user.permissions);
  const roleLabel = session.user.role;

  return (
    <div className={styles.account} data-testid="identity-bar" aria-label="Account">
      <p className={styles.signedIn}>
        Signed in as <strong>{session.user.displayName}</strong> ({roleLabel})
      </p>
      <div className={styles.accountActions}>
        {manageUsers ? (
          <button
            type="button"
            className={styles.headerOutlineBtn}
            onClick={() => router.push("/identity/admin")}
          >
            Manage users
          </button>
        ) : null}
        <button
          type="button"
          className={styles.headerOutlineBtn}
          onClick={() => router.push("/identity/change-password")}
        >
          Change password
        </button>
        <button
          type="button"
          className={styles.signIn}
          disabled={busy}
          onClick={async () => {
            setBusy(true);
            await client.signOut();
            router.replace("/sign-in");
          }}
        >
          {busy ? "Signing out…" : "Sign out"}
        </button>
      </div>
    </div>
  );
}