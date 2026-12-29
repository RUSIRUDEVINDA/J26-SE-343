import Image from "next/image";
import Link from "next/link";
import { DevelopmentSessionBar } from "./DevelopmentSessionBar";
import { IdentityHeaderActions } from "./IdentityHeaderActions";
import { identityMode } from "../../modules/identity/identityMode";
import { SignInLink } from "./SignInLink";
import {
  MAIN_MENU_PATH,
  SYSTEM_TITLE,
  SYSTEM_TITLE_SINHALA,
  SYSTEM_TITLE_TAMIL,
} from "@/shared/constants/navigation";
import styles from "./AppHeader.module.css";

export function AppHeader({
  unifiedAccount = false,
}: {
  unifiedAccount?: boolean;
}) {
  return (
    <header className={styles.header}>
      <div className={styles.brand}>
        <Link
          href={MAIN_MENU_PATH}
          className={styles.emblemLink}
          aria-label="Main menu"
          title="Main menu"
        >
          <Image
            src="/images/sri-lanka-emblem.png"
            alt=""
            width={48}
            height={48}
            className={styles.emblem}
            priority
          />
        </Link>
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
      {unifiedAccount ? (
        identityMode() === "standard" ? (
          <IdentityHeaderActions />
        ) : (
          <DevelopmentSessionBar compact />
        )
      ) : (
        <SignInLink className={styles.signIn} />
      )}
    </header>
  );
}