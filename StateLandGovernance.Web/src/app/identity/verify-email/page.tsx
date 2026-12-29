"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { PageLayout } from "@/shared/components/PageLayout";
import styles from "@/app/sign-in/sign-in.module.css";
import { identityClient } from "@/modules/identity/session";

export default function VerifyEmailPage() {
  const params = useSearchParams();
  const token = params.get("token") ?? "";
  const [message, setMessage] = useState("Confirming your email…");
  const [ok, setOk] = useState<boolean | null>(null);

  useEffect(() => {
    if (!token) {
      setOk(false);
      setMessage("This verification link is invalid.");
      return;
    }
    void identityClient().verifyEmail(token).then((result) => {
      setOk(result.ok);
      setMessage(result.message);
    });
  }, [token]);

  return (
    <PageLayout showSidebar={false}>
      <section className={styles.background}>
        <div className={styles.card}>
          <h1>Email verification</h1>
          <p role={ok === false ? "alert" : "status"}>{message}</p>
          {ok && (
            <p>
              <Link href="/sign-in">Sign in</Link>
            </p>
          )}
        </div>
      </section>
    </PageLayout>
  );
}