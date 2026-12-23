export type IdentityMode = "legacy" | "dual" | "standard";

export function parseIdentityMode(value: string | undefined | null): IdentityMode {
  const v = (value ?? "").trim().toLowerCase();
  return v === "dual" || v === "standard" ? v : "legacy";
}

/** NEXT_PUBLIC_IDENTITY_MODE = legacy | dual | standard. Anything else (or unset) is legacy. */
export function identityMode(): IdentityMode {
  return parseIdentityMode(process.env.NEXT_PUBLIC_IDENTITY_MODE);
}

export function identityBase(): string {
  return (process.env.NEXT_PUBLIC_API_BASE_URL?.replace(/\/$/, "") || "http://localhost:5264").replace("http://127.0.0.1:", "http://localhost:");
}
