"use client";
import Link from "next/link";
import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { developmentEnabled, developmentApiBase, readDevelopmentSession, clearDevelopmentSession, signOutDevelopment, type DevelopmentSession } from "@/lib/developmentSession";

/** Compact auth-state control retained for any legacy PageLayout consumers. */
export function DevelopmentSessionBar() {
  const router = useRouter();
  const [enabled, setEnabled] = useState(false);
  const [session, setSession] = useState<DevelopmentSession | null>(null);
  const [notice, setNotice] = useState("");
  const role = session?.user.displayRole || session?.user.role || "";
  const rawName = session?.user.displayName || "";
  const name = /\b(development|test|demo)\b/i.test(rawName) ? role : rawName;
  useEffect(() => {
    let active = true;
    const refresh = () => { if (active) setSession(readDevelopmentSession()); };
    void developmentEnabled().then(value => { if (active) setEnabled(value); refresh(); });
    window.addEventListener("development-session-changed", refresh);
    window.addEventListener("storage", refresh);
    return () => { active = false; window.removeEventListener("development-session-changed", refresh); window.removeEventListener("storage", refresh); };
  }, []);
  useEffect(() => {
    if (!session) return;
    void fetch(`${developmentApiBase()}/api/development-auth/me`, { headers: { Authorization: `Bearer ${session.accessToken}` } })
      .then(response => { if (response.status === 401) { clearDevelopmentSession(); setNotice("Your session has ended. Sign in again to continue."); } });
  }, [session?.accessToken]);
  if (!enabled) return null;
  return <div aria-label="Account session" className="account-session-control">
    {session ? <><span>{name}</span><Link href={session.user.home}>My work</Link><button type="button" onClick={async () => { try { await signOutDevelopment(); router.push("/sign-in"); router.refresh(); } catch (error) { setNotice(error instanceof Error ? error.message : "Sign-out failed."); } }}>Sign Out</button></> : <Link href="/sign-in">Sign In</Link>}
    {notice && <span role="status">{notice}</span>}
  </div>;
}
