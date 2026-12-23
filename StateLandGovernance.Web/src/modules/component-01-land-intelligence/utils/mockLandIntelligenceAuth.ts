/**
 * NON-PRODUCTION: fixed demo credentials for Component 1 viva / local UI only.
 * Not real authentication. API JWTs are still minted via the dev session endpoint.
 */
import {
  LAND_INTELLIGENCE_BASE,
  landIntelligenceFullNavItems,
  type NavItem,
} from "@/shared/constants/navigation";
import {
  clearAllLandIntelligenceTokens,
  ensureApplicantAccessToken,
  ensureAuthorityAccessToken,
  ensureOfficerAccessToken,
} from "./landIntelligenceSession";

export type LandIntelligenceMockRole = "customer" | "officer" | "authority";

const MOCK_ROLES: LandIntelligenceMockRole[] = [
  "customer",
  "officer",
  "authority",
];

export type MockLandIntelligenceSession = {
  role: LandIntelligenceMockRole;
  email: string;
  signedInAt: string;
};

const SESSION_KEY = "component01.mockLandIntelligenceAuth";
const MOCK_AUTH_EVENT = "component01.mockAuth.changed";

/**
 * useSyncExternalStore compares snapshots with Object.is. Parsing sessionStorage
 * on every read would allocate a new object and retrigger render forever.
 */
let sessionSnapshot: {
  raw: string | null;
  value: MockLandIntelligenceSession | null;
} = { raw: null, value: null };

const MOCK_PASSWORD = "123456";

const MOCK_USERS: Record<
  string,
  { role: LandIntelligenceMockRole; email: string }
> = {
  "ravindu@gmail.com": { role: "customer", email: "ravindu@gmail.com" },
  "officer@gmail.com": { role: "officer", email: "officer@gmail.com" },
  "authority@gmail.com": { role: "authority", email: "authority@gmail.com" },
};

function normalizeEmail(email: string): string {
  return email.trim().toLowerCase();
}

export function mockLandIntelligenceHome(
  role: LandIntelligenceMockRole,
): string {
  if (role === "officer") {
    return `${LAND_INTELLIGENCE_BASE}/parcels`;
  }
  if (role === "authority") {
    return `${LAND_INTELLIGENCE_BASE}/authority/lease-interest-queue`;
  }
  return LAND_INTELLIGENCE_BASE;
}

function normalizeLandPath(pathname: string): string {
  return pathname.split("?")[0].replace(/\/$/, "") || "/";
}

function isAuthorityLandPath(pathname: string): boolean {
  const base = LAND_INTELLIGENCE_BASE.replace(/\/$/, "");
  return normalizeLandPath(pathname).startsWith(`${base}/authority`);
}

function parseStoredSession(
  raw: string,
): MockLandIntelligenceSession | null {
  try {
    const parsed = JSON.parse(raw) as Partial<MockLandIntelligenceSession>;
    if (
      !parsed.role ||
      !MOCK_ROLES.includes(parsed.role) ||
      typeof parsed.email !== "string" ||
      !parsed.email.trim()
    ) {
      return null;
    }
    return {
      role: parsed.role,
      email: parsed.email.trim(),
      signedInAt: parsed.signedInAt ?? "",
    };
  } catch {
    return null;
  }
}

export function readMockLandIntelligenceSession(): MockLandIntelligenceSession | null {
  if (typeof window === "undefined") {
    return null;
  }

  let raw: string | null;
  try {
    raw = window.sessionStorage.getItem(SESSION_KEY);
  } catch {
    return sessionSnapshot.value;
  }

  if (sessionSnapshot.raw === raw) {
    return sessionSnapshot.value;
  }

  const value = raw ? parseStoredSession(raw) : null;
  if (raw && !value) {
    try {
      window.sessionStorage.removeItem(SESSION_KEY);
    } catch {
      // ignore private mode / blocked storage
    }
    raw = null;
  }

  sessionSnapshot = { raw, value };
  return value;
}

function writeMockLandIntelligenceSession(
  session: MockLandIntelligenceSession,
): void {
  const raw = JSON.stringify(session);
  if (sessionSnapshot.raw === raw) {
    return;
  }
  window.sessionStorage.setItem(SESSION_KEY, raw);
  sessionSnapshot = { raw, value: session };
  window.dispatchEvent(new Event(MOCK_AUTH_EVENT));
}

export function clearMockLandIntelligenceSession(): void {
  if (typeof window === "undefined") {
    return;
  }
  window.sessionStorage.removeItem(SESSION_KEY);
  sessionSnapshot = { raw: null, value: null };
  clearAllLandIntelligenceTokens();
  window.dispatchEvent(new Event(MOCK_AUTH_EVENT));
}

export function subscribeMockLandIntelligenceAuth(
  onChange: () => void,
): () => void {
  const handler = () => onChange();
  window.addEventListener(MOCK_AUTH_EVENT, handler);
  window.addEventListener("storage", handler);
  return () => {
    window.removeEventListener(MOCK_AUTH_EVENT, handler);
    window.removeEventListener("storage", handler);
  };
}

export function validateMockCredentials(
  email: string,
  password: string,
): MockLandIntelligenceSession | null {
  const key = normalizeEmail(email);
  const user = MOCK_USERS[key];
  if (!user || password !== MOCK_PASSWORD) {
    return null;
  }
  return {
    role: user.role,
    email: user.email,
    signedInAt: new Date().toISOString(),
  };
}

function defaultSessionForRole(
  role: LandIntelligenceMockRole,
): MockLandIntelligenceSession {
  const email =
    role === "officer"
      ? "officer@gmail.com"
      : role === "authority"
        ? "authority@gmail.com"
        : "ravindu@gmail.com";
  return {
    role,
    email,
    signedInAt: new Date().toISOString(),
  };
}

/** Officer-only routes, customer-only routes, or paths allowed for either role. */
export function roleRequiredForPath(
  pathname: string,
): LandIntelligenceMockRole | "either" {
  if (isAuthorityLandPath(pathname)) {
    return "authority";
  }
  const customerOk = isLandIntelligencePathAllowed(pathname, "customer");
  const officerOk = isLandIntelligencePathAllowed(pathname, "officer");
  if (officerOk && !customerOk) {
    return "officer";
  }
  if (customerOk && !officerOk) {
    return "customer";
  }
  return "either";
}

/**
 * Research-demo workspace: no separate sign-in screen. Pick demo role from the route
 * and mint API tokens against the dev session endpoint.
 */
export function ensureMockLandIntelligenceSessionForPath(
  pathname: string,
): MockLandIntelligenceSession {
  if (typeof window === "undefined") {
    return defaultSessionForRole("customer");
  }

  const required = roleRequiredForPath(pathname);
  let session = readMockLandIntelligenceSession();

  if (required !== "either") {
    if (!session || session.role !== required) {
      clearAllLandIntelligenceTokens();
      session = {
        ...defaultSessionForRole(required),
        signedInAt: session?.signedInAt ?? new Date().toISOString(),
      };
      writeMockLandIntelligenceSession(session);
    }
    return session;
  }

  if (!session) {
    session = defaultSessionForRole("customer");
    writeMockLandIntelligenceSession(session);
    return session;
  }

  if (!isLandIntelligencePathAllowed(pathname, session.role)) {
    const alternate: LandIntelligenceMockRole =
      session.role === "customer" ? "officer" : "customer";
    if (isLandIntelligencePathAllowed(pathname, alternate)) {
      clearAllLandIntelligenceTokens();
      session = {
        ...defaultSessionForRole(alternate),
        signedInAt: new Date().toISOString(),
      };
      writeMockLandIntelligenceSession(session);
    }
  }

  return session;
}

export async function signInMockLandIntelligence(
  email: string,
  password: string,
): Promise<{ role: LandIntelligenceMockRole; homePath: string }> {
  const session = validateMockCredentials(email, password);
  if (!session) {
    throw new Error("Incorrect email or password.");
  }

  clearAllLandIntelligenceTokens();
  writeMockLandIntelligenceSession(session);

  const token =
    session.role === "officer"
      ? await ensureOfficerAccessToken()
      : session.role === "authority"
        ? await ensureAuthorityAccessToken()
        : await ensureApplicantAccessToken();

  if (!token) {
    clearMockLandIntelligenceSession();
    throw new Error(
      "Could not start a session. Ensure the local API is running with development Land Intelligence auth enabled.",
    );
  }

  return {
    role: session.role,
    homePath: mockLandIntelligenceHome(session.role),
  };
}

export function landIntelligenceNavItemsForRole(
  role: LandIntelligenceMockRole,
): NavItem[] {
  return landIntelligenceFullNavItems().filter((item) =>
    isLandIntelligencePathAllowed(normalizeLandPath(item.href), role),
  );
}

const UUID_SEGMENT =
  /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function isParcelCatalogPath(pathname: string): boolean {
  const normalized = pathname.replace(/\/$/, "") || "/";
  return normalized === `${LAND_INTELLIGENCE_BASE}/parcels`;
}

function isCustomerParcelDetailPath(pathname: string): boolean {
  const prefix = `${LAND_INTELLIGENCE_BASE}/parcels/`;
  if (!pathname.startsWith(prefix)) {
    return false;
  }
  const rest = pathname.slice(prefix.length);
  const segments = rest.split("/").filter(Boolean);
  if (segments.length === 0) {
    return false;
  }
  if (!UUID_SEGMENT.test(segments[0])) {
    return false;
  }
  if (segments.length === 1) {
    return true;
  }
  if (segments.length === 2) {
    return segments[1] === "map" || segments[1] === "lease-interest";
  }
  return false;
}

export function isLandIntelligencePathAllowed(
  pathname: string,
  role: LandIntelligenceMockRole,
): boolean {
  const normalized = normalizeLandPath(pathname);
  const base = LAND_INTELLIGENCE_BASE.replace(/\/$/, "");

  if (!normalized.startsWith(base)) {
    return false;
  }

  if (role === "authority") {
    return normalized.startsWith(`${base}/authority`);
  }

  if (role === "officer") {
    if (normalized === base) {
      return false;
    }
    if (isParcelCatalogPath(normalized)) {
      return true;
    }
    if (normalized.startsWith(`${base}/parcel-intelligence`)) {
      return true;
    }
    if (normalized.startsWith(`${base}/officer`)) {
      return true;
    }
    if (normalized.startsWith(`${base}/parcels/`)) {
      return true;
    }
    return false;
  }

  if (normalized === base) {
    return true;
  }
  if (isParcelCatalogPath(normalized)) {
    return false;
  }
  if (normalized.startsWith(`${base}/find-suitable-land`)) {
    return true;
  }
  if (normalized.startsWith(`${base}/recommendations`)) {
    return true;
  }
  if (normalized.startsWith(`${base}/my-requests`)) {
    return true;
  }
  if (normalized === `${base}/shortlist`) {
    return true;
  }
  if (normalized.startsWith(`${base}/knowledge-graph`)) {
    return true;
  }
  if (isCustomerParcelDetailPath(normalized)) {
    return true;
  }
  if (normalized.startsWith(`${base}/parcel-intelligence`)) {
    return false;
  }
  if (normalized.startsWith(`${base}/officer`)) {
    return false;
  }
  if (normalized.startsWith(`${base}/authority`)) {
    return false;
  }
  if (normalized.startsWith(`${base}/parcels`)) {
    return false;
  }

  return false;
}

export function mockLandIntelligenceRoleLabel(
  role: LandIntelligenceMockRole,
): string {
  if (role === "officer") {
    return "Officer";
  }
  if (role === "authority") {
    return "Authority";
  }
  return "Customer";
}
