"use client";
import { useEffect,useState } from "react";
import { useRouter } from "next/navigation";
import { developmentEnabled,signInDevelopment } from "@/lib/developmentSession";
import styles from "./sign-in.module.css";
import { PageLayout } from "@/shared/components/PageLayout";
export default function SignInPage() {
 const router=useRouter(); const [available,setAvailable]=useState<boolean>(); const [username,setUsername]=useState(""); const [password,setPassword]=useState("");const [error,setError]=useState("");const [busy,setBusy]=useState(false);
 useEffect(()=>{void developmentEnabled().then(setAvailable); const hint=new URLSearchParams(window.location.search).get("account"); if(hint==="research")setUsername(hint);},[]);
 return <PageLayout showSidebar={false}><section className={styles.background}><div className={styles.card}><h1>State Land Lease Information and Management System</h1><h2>Sign in</h2><p>Sign in to continue.</p>
 {available===false && <p role="alert">Sign-in is currently unavailable.</p>}
 {error && <p role="alert">{error}</p>}
 <form onSubmit={async e=>{e.preventDefault();setBusy(true);setError("");try{const session=await signInDevelopment(username,password);router.push(session.user.home);router.refresh();}catch(e){setError(e instanceof Error?e.message:"Sign-in failed");}finally{setBusy(false);}}}>
 <p><label>Account <input name="username" autoComplete="username" value={username} onChange={e=>setUsername(e.target.value)} required /></label></p>
 <p><label>Password <input name="password" type="password" autoComplete="current-password" value={password} onChange={e=>setPassword(e.target.value)} required /></label></p>
 <button disabled={!available||busy} type="submit">{busy?"Signing in…":"Sign In"}</button></form>
 </div></section></PageLayout>;
}
