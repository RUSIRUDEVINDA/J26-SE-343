"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { PageLayout } from "@/shared/components/PageLayout";
import { MAIN_MENU_PATH } from "@/shared/constants/navigation";
import { identityClient } from "@/modules/identity/session";
import { canManageUsers, PlatformPermissions } from "@/modules/identity/platformPermissions";
import { identityBase } from "@/modules/identity/identityMode";
import styles from "./admin.module.css";

type AdminUser = {
  id: string;
  username: string;
  email: string;
  displayName: string;
  displayRole?: string;
  role: string;
  institutionCode?: string;
  status: string;
  permissions: string[];
};

const PERMISSION_LABELS: Record<string, string> = {
  [PlatformPermissions.UsersManage]: "Manage users",
  [PlatformPermissions.UsersView]: "View users",
  [PlatformPermissions.LandIntelligenceApplicant]: "Land Intelligence — applicant access",
  [PlatformPermissions.LandIntelligenceOfficerVerify]: "Officer — verification queue",
  [PlatformPermissions.LandIntelligenceOfficerValuation]: "Officer — valuation queue",
  [PlatformPermissions.LandIntelligenceOfficerLookup]: "Officer — applicant lookup",
  [PlatformPermissions.LandIntelligenceAuthorityDecide]: "Authority — review queue",
};

const ASSIGNABLE_PERMISSIONS = Object.values(PlatformPermissions).filter(
  (p) => p !== PlatformPermissions.Admin,
);

const INSTITUTION_OPTIONS = [
  "COMMISSIONER",
  "VALUATION_DEPARTMENT",
  "DS",
  "MINISTRY_OF_LANDS",
  "SURVEY_DEPARTMENT",
];

function CredentialRow({
  label,
  value,
  mono,
}: {
  label: string;
  value: string;
  mono?: boolean;
}) {
  const [copied, setCopied] = useState(false);
  async function copy() {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 2000);
    } catch {
      /* ignore */
    }
  }
  return (
    <div className={styles.credentialRow}>
      <dt className={styles.credentialLabel}>{label}</dt>
      <dd className={styles.credentialValueWrap}>
        <code className={mono ? styles.credentialMono : styles.credentialValue}>{value}</code>
        <button type="button" className={styles.ghostBtn} onClick={() => void copy()}>
          {copied ? "Copied" : "Copy"}
        </button>
      </dd>
    </div>
  );
}

function PermissionPicker({
  selected,
  onChange,
}: {
  selected: string[];
  onChange: (next: string[]) => void;
}) {
  return (
    <ul className={styles.permissionGrid} aria-label="Permissions">
      {ASSIGNABLE_PERMISSIONS.map((permission) => (
        <li key={permission} className={styles.permissionItem}>
          <input
            type="checkbox"
            checked={selected.includes(permission)}
            onChange={(e) => {
              onChange(
                e.target.checked
                  ? [...selected, permission]
                  : selected.filter((p) => p !== permission),
              );
            }}
          />
          <span>
            {PERMISSION_LABELS[permission] ?? permission}
            <span className={styles.permissionCode}>{permission}</span>
          </span>
        </li>
      ))}
    </ul>
  );
}

export default function IdentityAdminPage() {
  const [users, setUsers] = useState<AdminUser[]>([]);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);

  const [email, setEmail] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [institution, setInstitution] = useState("VALUATION_DEPARTMENT");
  const [password, setPassword] = useState("");
  const [createPermissions, setCreatePermissions] = useState<string[]>([
    PlatformPermissions.LandIntelligenceOfficerVerify,
  ]);

  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<AdminUser | null>(null);
  const [editDisplayName, setEditDisplayName] = useState("");
  const [editDisplayRole, setEditDisplayRole] = useState("");
  const [editInstitution, setEditInstitution] = useState("");
  const [editPermissions, setEditPermissions] = useState<string[]>([]);
  const [resetPassword, setResetPassword] = useState("");
  const [issuedCredentials, setIssuedCredentials] = useState<{
    displayName: string;
    email: string;
    temporaryPassword: string;
  } | null>(null);

  const session = identityClient().current();
  const allowed = canManageUsers(session?.user.permissions);
  const api = useMemo(() => identityBase(), []);

  const load = useCallback(async () => {
    const response = await identityClient().fetchWithAuth(`${api}/api/identity/admin/users`);
    if (response.ok) {
      setUsers((await response.json()) as AdminUser[]);
      setError("");
      return;
    }
    if (!response.ok) {
      let message = "Could not load users.";
      try {
        const body = (await response.json()) as { detail?: string };
        message = body.detail ?? message;
      } catch {
        message = response.statusText || message;
      }
      setError(message);
    }
  }, [api]);

  useEffect(() => {
    if (allowed) void load();
  }, [allowed, load]);

  function openCreate() {
    setCreating(true);
    setEditing(null);
    setError("");
    setNotice("");
  }

  function closeCreate() {
    setCreating(false);
  }

  function openEdit(user: AdminUser) {
    setCreating(false);
    setEditing(user);
    setEditDisplayName(user.displayName);
    setEditDisplayRole(user.displayRole ?? user.role);
    setEditInstitution(user.institutionCode ?? "");
    setEditPermissions([...user.permissions.filter((p) => p !== PlatformPermissions.Admin)]);
    setResetPassword("");
    setError("");
    setNotice("");
  }

  function closeEdit() {
    setEditing(null);
    setResetPassword("");
  }

  async function createOfficer(event: React.FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError("");
    setNotice("");
    const response = await identityClient().fetchWithAuth(`${api}/api/identity/admin/users`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        email,
        username: email,
        displayName,
        institutionCode: institution,
        password: password || undefined,
        permissions: createPermissions,
      }),
    });
    setBusy(false);
    if (!response.ok) {
      const body = (await response.json()) as { detail?: string };
      setError(body.detail ?? "Could not create officer.");
      return;
    }
    const body = (await response.json()) as {
      email?: string;
      temporaryPassword?: string | null;
    };
    if (body.temporaryPassword) {
      setIssuedCredentials({
        displayName: displayName.trim() || email.trim(),
        email: body.email ?? email.trim(),
        temporaryPassword: body.temporaryPassword,
      });
      setNotice("");
    } else {
      setNotice("Officer account created. Share the password you set using your organisation’s secure channel.");
      setIssuedCredentials(null);
    }
    setEmail("");
    setDisplayName("");
    setPassword("");
    closeCreate();
    await load();
  }

  async function saveEdit(event: React.FormEvent) {
    event.preventDefault();
    if (!editing) return;
    setBusy(true);
    setError("");
    setNotice("");
    const response = await identityClient().fetchWithAuth(
      `${api}/api/identity/admin/users/${editing.id}`,
      {
        method: "PUT",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          displayName: editDisplayName,
          displayRole: editDisplayRole,
          institutionCode: editing.role === "Officer" ? editInstitution : undefined,
          permissions: editPermissions,
        }),
      },
    );
    if (!response.ok) {
      setBusy(false);
      if (response.status === 404) {
        setError(
          "Save failed: the API does not expose user update yet. Stop dotnet run, run dotnet build in StateLandGovernance/src/Api, then start the API again.",
        );
        return;
      }
      let message = "Could not save changes.";
      try {
        const body = (await response.json()) as { detail?: string; title?: string };
        message = body.detail ?? body.title ?? message;
      } catch {
        message = response.statusText || message;
      }
      setError(message);
      return;
    }
    if (resetPassword.trim()) {
      const pwRes = await identityClient().fetchWithAuth(
        `${api}/api/identity/admin/users/${editing.id}/reset-password`,
        {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ password: resetPassword, mustChange: true }),
        },
      );
      if (!pwRes.ok) {
        setBusy(false);
        const body = (await pwRes.json()) as { detail?: string };
        setError(body.detail ?? "Profile saved but password reset failed.");
        await load();
        return;
      }
    }
    setBusy(false);
    setNotice(`Updated ${editDisplayName}.`);
    closeEdit();
    await load();
  }

  async function toggleActive(user: AdminUser) {
    const active = user.status !== "active";
    setBusy(true);
    setError("");
    const path = active ? "enable" : "disable";
    const response = await identityClient().fetchWithAuth(
      `${api}/api/identity/admin/users/${user.id}/${path}`,
      { method: "POST" },
    );
    setBusy(false);
    if (!response.ok) {
      setError(`Could not ${active ? "enable" : "disable"} user.`);
      return;
    }
    setNotice(`${user.displayName} is now ${active ? "active" : "disabled"}.`);
    if (editing?.id === user.id) closeEdit();
    await load();
  }

  if (!session) {
    return (
      <PageLayout showSidebar={false}>
        <p>
          <Link href="/sign-in?returnTo=/identity/admin">Sign in</Link> to continue.
        </p>
      </PageLayout>
    );
  }

  if (!allowed) {
    return (
      <PageLayout showSidebar={false}>
        <p role="alert">You do not have permission to manage users.</p>
      </PageLayout>
    );
  }

  return (
    <PageLayout showSidebar={false}>
      <div className={styles.page}>
        <header className={styles.header}>
          <div className={styles.headerMain}>
            <span className={styles.badge}>STATE LAND GOVERNANCE</span>
            <h1 className={styles.title}>User administration</h1>
            <p className={styles.subtitle}>
              Provision officers, assign Land Intelligence permissions, and maintain platform accounts. Applicants
              self-register via <Link href="/identity/sign-up">sign-up</Link>.
            </p>
          </div>
          <div className={styles.headerActions}>
            <Link href={MAIN_MENU_PATH} className={styles.outlineBtn}>
              ← Main menu
            </Link>
          </div>
        </header>

        {error && (
          <p className={styles.alert} role="alert">
            {error}
          </p>
        )}
        {notice && (
          <p className={styles.success} role="status">
            {notice}
          </p>
        )}

        <div className={styles.layout}>
          <section className={styles.panel}>
            <div className={styles.panelHeader}>
              <h2 className={styles.panelTitle}>
                Directory <span className={styles.panelTitleCount}>({users.length})</span>
              </h2>
              <button type="button" className={styles.primaryBtn} onClick={openCreate}>
                + Create officer
              </button>
            </div>
            <div className={styles.tableWrap}>
              {users.length === 0 ? (
                <p className={styles.emptyState}>No users yet. Create an officer account to get started.</p>
              ) : (
                <table className={styles.table}>
                  <thead>
                    <tr>
                      <th>User</th>
                      <th>Role</th>
                      <th>Status</th>
                      <th>Permissions</th>
                      <th aria-label="Actions" />
                    </tr>
                  </thead>
                  <tbody>
                    {users.map((user) => {
                      const isAdmin = user.permissions.includes(PlatformPermissions.Admin);
                      const loginLabel =
                        user.email.toLowerCase() === user.username.toLowerCase()
                          ? user.email
                          : `${user.email} · ${user.username}`;
                      return (
                        <tr key={user.id}>
                          <td>
                            <div className={styles.userCell}>
                              <span className={styles.userName}>{user.displayName}</span>
                              <span className={styles.userMeta}>{loginLabel}</span>
                            </div>
                          </td>
                          <td>
                            <div className={styles.roleCell}>
                              <span className={styles.roleLabel}>{user.displayRole ?? user.role}</span>
                              {user.institutionCode ? (
                                <span className={styles.institutionBadge}>{user.institutionCode}</span>
                              ) : null}
                            </div>
                          </td>
                          <td>
                            <span
                              className={`${styles.statusPill} ${
                                user.status === "active" ? styles.statusActive : styles.statusDisabled
                              }`}
                            >
                              <span className={styles.statusDot} aria-hidden />
                              {user.status === "active" ? "Active" : "Disabled"}
                            </span>
                          </td>
                          <td>
                            <div className={styles.tagList}>
                              {isAdmin ? (
                                <span className={`${styles.tag} ${styles.tagAdmin}`}>Platform admin · full access</span>
                              ) : (
                                user.permissions.map((p) => (
                                  <span key={p} className={styles.tag}>
                                    {PERMISSION_LABELS[p] ?? p}
                                  </span>
                                ))
                              )}
                            </div>
                          </td>
                          <td>
                            <div className={styles.rowActions}>
                              <button type="button" className={styles.ghostBtn} onClick={() => openEdit(user)}>
                                Edit
                              </button>
                            </div>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              )}
            </div>
          </section>
        </div>

        {creating && (
          <div
            className={styles.dialogBackdrop}
            role="presentation"
            onClick={(e) => {
              if (e.target === e.currentTarget) closeCreate();
            }}
          >
            <div className={styles.dialog} role="dialog" aria-labelledby="create-user-title">
              <div className={styles.dialogHeader}>
                <div>
                  <h2 id="create-user-title" className={styles.dialogTitle}>
                    Create officer
                  </h2>
                  <p className={styles.muted}>Applicants self-register via sign-up; officers are provisioned here.</p>
                </div>
                <button type="button" className={styles.ghostBtn} onClick={closeCreate}>
                  Close
                </button>
              </div>
              <form className={styles.form} onSubmit={createOfficer}>
                <div className={styles.field}>
                  <label className={styles.label} htmlFor="create-email">
                    Email
                  </label>
                  <input
                    id="create-email"
                    className={styles.input}
                    type="email"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    required
                  />
                </div>
                <div className={styles.field}>
                  <label className={styles.label} htmlFor="create-display">
                    Display name
                  </label>
                  <input
                    id="create-display"
                    className={styles.input}
                    value={displayName}
                    onChange={(e) => setDisplayName(e.target.value)}
                    required
                  />
                </div>
                <div className={styles.field}>
                  <label className={styles.label} htmlFor="create-institution">
                    Institution
                  </label>
                  <select
                    id="create-institution"
                    className={styles.select}
                    value={institution}
                    onChange={(e) => setInstitution(e.target.value)}
                  >
                    {INSTITUTION_OPTIONS.map((code) => (
                      <option key={code} value={code}>
                        {code}
                      </option>
                    ))}
                  </select>
                </div>
                <div className={styles.field}>
                  <label className={styles.label} htmlFor="create-password">
                    Temporary password
                  </label>
                  <input
                    id="create-password"
                    className={styles.input}
                    type="password"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    placeholder="Leave blank to generate a one-time password"
                    autoComplete="new-password"
                  />
                  <span className={styles.muted}>
                    If left blank, a random password is generated once and shown to you after create. Copy it and
                    share it securely with the officer; they must change it at first sign-in. Email delivery is not
                    enabled in this environment.
                  </span>
                </div>
                <div className={styles.field}>
                  <span className={styles.label}>Permissions</span>
                  <PermissionPicker selected={createPermissions} onChange={setCreatePermissions} />
                </div>
                <div className={styles.dialogActions}>
                  <button type="button" className={styles.ghostBtn} onClick={closeCreate} disabled={busy}>
                    Cancel
                  </button>
                  <button className={styles.primaryBtn} type="submit" disabled={busy}>
                    {busy ? "Creating…" : "Create officer"}
                  </button>
                </div>
              </form>
            </div>
          </div>
        )}

        {issuedCredentials && (
          <div
            className={styles.dialogBackdrop}
            role="presentation"
            onClick={(e) => {
              if (e.target === e.currentTarget) setIssuedCredentials(null);
            }}
          >
            <div className={styles.dialog} role="dialog" aria-labelledby="credentials-title">
              <div className={styles.dialogHeader}>
                <div>
                  <h2 id="credentials-title" className={styles.dialogTitle}>
                    Officer credentials
                  </h2>
                  <p className={styles.muted}>
                    This password is shown only once. Store or share it through your organisation’s secure channel.
                  </p>
                </div>
                <button type="button" className={styles.ghostBtn} onClick={() => setIssuedCredentials(null)}>
                  Close
                </button>
              </div>
              <dl className={styles.credentialList}>
                <CredentialRow label="Name" value={issuedCredentials.displayName} />
                <CredentialRow label="Sign-in email" value={issuedCredentials.email} />
                <CredentialRow label="Temporary password" value={issuedCredentials.temporaryPassword} mono />
              </dl>
              <p className={styles.muted}>
                The officer signs in at <strong>/sign-in</strong> and will be prompted to choose a new password.
              </p>
              <div className={styles.dialogActions}>
                <button type="button" className={styles.primaryBtn} onClick={() => setIssuedCredentials(null)}>
                  I have copied the password
                </button>
              </div>
            </div>
          </div>
        )}

        {editing && (
          <div
            className={styles.dialogBackdrop}
            role="presentation"
            onClick={(e) => {
              if (e.target === e.currentTarget) closeEdit();
            }}
          >
            <div className={styles.dialog} role="dialog" aria-labelledby="edit-user-title">
              <div className={styles.dialogHeader}>
                <div>
                  <h2 id="edit-user-title" className={styles.dialogTitle}>
                    Edit user
                  </h2>
                  <p className={styles.muted}>{editing.email}</p>
                </div>
                <button type="button" className={styles.ghostBtn} onClick={closeEdit}>
                  Close
                </button>
              </div>
              <form className={styles.form} onSubmit={saveEdit}>
                <div className={styles.field}>
                  <label className={styles.label} htmlFor="edit-display">
                    Display name
                  </label>
                  <input
                    id="edit-display"
                    className={styles.input}
                    value={editDisplayName}
                    onChange={(e) => setEditDisplayName(e.target.value)}
                    required
                  />
                </div>
                <div className={styles.field}>
                  <label className={styles.label} htmlFor="edit-role-label">
                    Display role label
                  </label>
                  <input
                    id="edit-role-label"
                    className={styles.input}
                    value={editDisplayRole}
                    onChange={(e) => setEditDisplayRole(e.target.value)}
                  />
                  <span className={styles.muted}>Account type: {editing.role}</span>
                </div>
                {editing.role === "Officer" && (
                  <div className={styles.field}>
                    <label className={styles.label} htmlFor="edit-institution">
                      Institution
                    </label>
                    <select
                      id="edit-institution"
                      className={styles.select}
                      value={editInstitution}
                      onChange={(e) => setEditInstitution(e.target.value)}
                    >
                      {INSTITUTION_OPTIONS.map((code) => (
                        <option key={code} value={code}>
                          {code}
                        </option>
                      ))}
                    </select>
                  </div>
                )}
                {!editing.permissions.includes(PlatformPermissions.Admin) && (
                  <div className={styles.field}>
                    <span className={styles.label}>Permissions</span>
                    <PermissionPicker selected={editPermissions} onChange={setEditPermissions} />
                  </div>
                )}
                {editing.permissions.includes(PlatformPermissions.Admin) && (
                  <p className={styles.muted}>
                    This account has platform admin; permission checkboxes are managed only via secure
                    bootstrap tooling.
                  </p>
                )}
                <div className={styles.field}>
                  <label className={styles.label} htmlFor="edit-password">
                    Set new password (optional)
                  </label>
                  <input
                    id="edit-password"
                    className={styles.input}
                    type="password"
                    value={resetPassword}
                    onChange={(e) => setResetPassword(e.target.value)}
                    placeholder="Leave blank to keep current password"
                    autoComplete="new-password"
                  />
                </div>
                <div className={styles.dialogActions}>
                  <button
                    type="button"
                    className={styles.ghostBtn}
                    disabled={busy}
                    onClick={() => void toggleActive(editing)}
                  >
                    {editing.status === "active" ? "Disable account" : "Enable account"}
                  </button>
                  <button className={styles.primaryBtn} type="submit" disabled={busy}>
                    {busy ? "Saving…" : "Save changes"}
                  </button>
                </div>
              </form>
            </div>
          </div>
        )}
      </div>
    </PageLayout>
  );
}