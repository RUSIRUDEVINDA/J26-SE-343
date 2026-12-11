"use client";
import Link from "next/link";
import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import Image from "next/image";
import {
  SYSTEM_TITLE,
  SYSTEM_TITLE_SINHALA,
  SYSTEM_TITLE_TAMIL,
} from "@/shared/constants/navigation";
import styles from "./AppHeader.module.css";
import { readDevelopmentSession, signOutDevelopment, type DevelopmentSession } from "@/lib/developmentSession";

export function AppHeader() {
  const router = useRouter();
  const [session, setSession] = useState<DevelopmentSession | null>(null);
  const userRole = session?.user.displayRole || session?.user.role || "";
  const rawName = session?.user.displayName || "";
  const displayName = /\b(development|test|demo)\b/i.test(rawName) ? userRole : rawName;
  const displayRole = displayName === userRole ? "" : userRole;
  useEffect(() => {
    const refresh = () => setSession(readDevelopmentSession());
    refresh();
    window.addEventListener("development-session-changed", refresh);
    window.addEventListener("storage", refresh);
    return () => { window.removeEventListener("development-session-changed", refresh); window.removeEventListener("storage", refresh); };
  }, []);
  async function signOut() {
    try { await signOutDevelopment(); router.push("/sign-in"); router.refresh(); }
    catch (error) { window.alert(error instanceof Error ? error.message : "Sign-out failed."); }
  }
  return (
    <header className={styles.header}>
      <div className={styles.brand}>
        <Image
          src="/images/sri-lanka-emblem.png"
          alt="Coat of arms of Sri Lanka"
          width={48}
          height={48}
          className={styles.emblem}
          priority
        />
        <div className={styles.titles}>
          <p className={styles.sinhala} lang="si">
            {SYSTEM_TITLE_SINHALA}
          </p>
          <p className={styles.tamil} lang="ta">
            {SYSTEM_TITLE_TAMIL}
          </p>
          <p className={styles.english} lang="en">
            {SYSTEM_TITLE}
          </p>
        </div>
      </div>
      <div className={styles.auth}>
        {session ? <><span className={styles.identity}>{displayName}{displayRole && <small>{displayRole}</small>}</span><button type="button" onClick={() => void signOut()}>Sign Out</button></> : <Link href="/sign-in">Sign In</Link>}
      </div>
    </header>
  );
}
