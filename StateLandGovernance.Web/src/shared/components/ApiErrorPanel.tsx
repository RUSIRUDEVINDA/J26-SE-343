"use client";

import { ApiClientError } from "@/lib/apiClient";
import { landIntelligenceHomeForPermissions } from "@/modules/identity/platformPermissions";
import { currentIdentitySession } from "@/modules/identity/session";
import { MAIN_MENU_PATH } from "@/shared/constants/navigation";
import { Button } from "./Button";
import { ErrorMessage } from "./ErrorMessage";
import styles from "./StatePanels.module.css";

export function userFacingApiError(error: ApiClientError): {
  title: string;
  message: string;
  showRetry: boolean;
} {
  if (error.status === 403) {
    return {
      title: "Access not available",
      message:
        "Your account cannot use this applicant feature.",
      showRetry: false,
    };
  }
  if (error.status === 401) {
    return {
      title: "Sign-in required",
      message: error.detail || "Please sign in to continue.",
      showRetry: false,
    };
  }
  const title =
    error.title && !["Forbidden", "Unauthorized", "Error"].includes(error.title)
      ? error.title
      : "Unable to complete this action";
  return {
    title,
    message: error.detail || "Something went wrong. Please try again later.",
    showRetry: true,
  };
}

export function ApiErrorPanel({
  error,
  onRetry,
}: {
  error: ApiClientError;
  onRetry?: () => void;
}) {
  const facing = userFacingApiError(error);
  const session = currentIdentitySession();
  const workspaceHome = session
    ? landIntelligenceHomeForPermissions(session.user.permissions)
    : MAIN_MENU_PATH;

  return (
    <div className={styles.errorActions}>
      <ErrorMessage title={facing.title} message={facing.message} />
      <div className={styles.errorButtonRow}>
        {error.status === 403 ? (
          <Button href={workspaceHome} variant="primary">
            Go to your Land Intelligence workspace
          </Button>
        ) : null}
        {error.status === 401 ? (
          <Button href="/sign-in" variant="primary">
            Sign in
          </Button>
        ) : null}
        {facing.showRetry && onRetry ? (
          <Button type="button" variant="secondary" onClick={onRetry}>
            Try again
          </Button>
        ) : null}
      </div>
    </div>
  );
}