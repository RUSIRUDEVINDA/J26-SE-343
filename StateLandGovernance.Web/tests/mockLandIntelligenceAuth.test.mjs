import assert from "node:assert/strict";
import test from "node:test";

const {
  validateMockCredentials,
  isLandIntelligencePathAllowed,
  landIntelligenceNavItemsForRole,
  mockLandIntelligenceHome,
  readMockLandIntelligenceSession,
} = await import(
  "../src/modules/component-01-land-intelligence/utils/mockLandIntelligenceAuth.ts"
);

const {
  landIntelligenceFullNavItems,
  landIntelligenceNavItemsForPlatformUser,
} = await import("../src/shared/constants/navigation.ts");

const parcelId = "380bd64e-699c-61fd-227e-1a7611f70c36";

test("validateMockCredentials accepts demo users case-insensitively", () => {
  const customer = validateMockCredentials("Ravindu@gmail.com", "123456");
  assert.equal(customer?.role, "customer");
  assert.equal(customer?.email, "ravindu@gmail.com");

  const officer = validateMockCredentials("officer@gmail.com", "123456");
  assert.equal(officer?.role, "officer");

  const authority = validateMockCredentials("authority@gmail.com", "123456");
  assert.equal(authority?.role, "authority");
  assert.equal(authority?.email, "authority@gmail.com");

  assert.equal(validateMockCredentials("ravindu@gmail.com", "wrong"), null);
  assert.equal(validateMockCredentials("unknown@test.com", "123456"), null);
});

test("mockLandIntelligenceHome paths", () => {
  assert.equal(mockLandIntelligenceHome("customer"), "/land-intelligence");
  assert.equal(
    mockLandIntelligenceHome("officer"),
    "/land-intelligence/parcels",
  );
  assert.equal(
    mockLandIntelligenceHome("authority"),
    "/land-intelligence/authority/lease-interest-queue",
  );
});

test("customer path allow-list", () => {
  assert.equal(isLandIntelligencePathAllowed("/land-intelligence", "customer"), true);
  assert.equal(
    isLandIntelligencePathAllowed("/land-intelligence/recommendations", "customer"),
    true,
  );
  assert.equal(
    isLandIntelligencePathAllowed(
      `/land-intelligence/parcels/${parcelId}/lease-interest`,
      "customer",
    ),
    true,
  );
  assert.equal(
    isLandIntelligencePathAllowed("/land-intelligence/shortlist", "customer"),
    true,
  );
  assert.equal(
    isLandIntelligencePathAllowed("/land-intelligence/shortlist", "officer"),
    false,
  );
  assert.equal(
    isLandIntelligencePathAllowed("/land-intelligence/parcels", "customer"),
    false,
  );
  assert.equal(
    isLandIntelligencePathAllowed(
      "/land-intelligence/officer/lease-interest-queue",
      "customer",
    ),
    false,
  );
});

test("authority path allow-list", () => {
  assert.equal(
    isLandIntelligencePathAllowed(
      "/land-intelligence/authority/lease-interest-queue",
      "authority",
    ),
    true,
  );
  assert.equal(
    isLandIntelligencePathAllowed(
      "/land-intelligence/authority/lease-interest-queue",
      "customer",
    ),
    false,
  );
  assert.equal(
    isLandIntelligencePathAllowed(
      "/land-intelligence/authority/lease-interest-queue",
      "officer",
    ),
    false,
  );
});

test("officer path allow-list", () => {
  assert.equal(
    isLandIntelligencePathAllowed("/land-intelligence/parcels", "officer"),
    true,
  );
  assert.equal(
    isLandIntelligencePathAllowed(
      "/land-intelligence/officer/lease-interest-queue",
      "officer",
    ),
    true,
  );
  assert.equal(
    isLandIntelligencePathAllowed("/land-intelligence", "officer"),
    false,
  );
  assert.equal(
    isLandIntelligencePathAllowed("/land-intelligence/my-requests", "officer"),
    false,
  );
});

function navHrefs(role) {
  return landIntelligenceNavItemsForRole(role).map((item) => item.href);
}

test("officer and authority nav requires valuation or commissioner platform sign-in", () => {
  const officerPath = (hrefs) =>
    hrefs.some((href) => href.includes("/officer/") || href.includes("/authority/"));

  assert.ok(!officerPath(landIntelligenceNavItemsForPlatformUser(null).map((i) => i.href)));
  assert.ok(!officerPath(landIntelligenceNavItemsForPlatformUser("applicant").map((i) => i.href)));
  assert.ok(officerPath(landIntelligenceNavItemsForPlatformUser("valuation").map((i) => i.href)));
  assert.ok(officerPath(landIntelligenceNavItemsForPlatformUser("commissioner").map((i) => i.href)));
  assert.ok(
    landIntelligenceNavItemsForPlatformUser("Commissioner")
      .map((i) => i.href)
      .includes("/land-intelligence/authority/lease-interest-queue"),
  );

  const valuationNav = landIntelligenceNavItemsForPlatformUser("valuation").map(
    (i) => i.href,
  );
  assert.ok(!valuationNav.includes("/land-intelligence"));
  assert.ok(!valuationNav.includes("/land-intelligence/find-suitable-land"));
  assert.ok(!valuationNav.includes("/land-intelligence/my-requests"));
});

test("land intelligence sidebar lists direct URLs for all demo routes", () => {
  const hrefs = landIntelligenceFullNavItems().map((item) => item.href);
  assert.ok(hrefs.includes("/land-intelligence/officer/lease-interest-queue"));
  assert.ok(
    hrefs.includes("/land-intelligence/officer/lease-interest-valuation-queue"),
  );
  assert.ok(hrefs.includes("/land-intelligence/authority/lease-interest-queue"));
});

test("sidebar nav is filtered per demo role", () => {
  const customer = navHrefs("customer");
  assert.ok(customer.includes("/land-intelligence/shortlist"));
  assert.ok(customer.includes("/land-intelligence/find-suitable-land"));
  assert.ok(customer.includes("/land-intelligence/my-requests"));
  assert.ok(!customer.includes("/land-intelligence/parcels"));
  assert.ok(
    !customer.some((href) => href.includes("/officer/")),
  );
  assert.ok(
    !customer.some((href) => href.includes("/authority/")),
  );

  const officer = navHrefs("officer");
  assert.ok(officer.includes("/land-intelligence/parcels"));
  assert.ok(
    officer.some((href) => href.includes("/officer/lease-interest-queue")),
  );
  assert.ok(!officer.includes("/land-intelligence/my-requests"));
  assert.ok(!officer.includes("/land-intelligence/shortlist"));

  const authority = navHrefs("authority");
  assert.deepEqual(authority, [
    "/land-intelligence/authority/lease-interest-queue",
  ]);
});

test("readMockLandIntelligenceSession caches the snapshot object", () => {
  const store = new Map();
  globalThis.window = {
    sessionStorage: {
      getItem(key) {
        return store.has(key) ? store.get(key) : null;
      },
      setItem(key, value) {
        store.set(key, String(value));
      },
      removeItem(key) {
        store.delete(key);
      },
    },
    dispatchEvent() {
      return true;
    },
  };

  const key = "component01.mockLandIntelligenceAuth";
  store.set(
    key,
    JSON.stringify({
      role: "customer",
      email: "ravindu@gmail.com",
      signedInAt: "2026-10-25T00:00:00.000Z",
    }),
  );

  const first = readMockLandIntelligenceSession();
  const second = readMockLandIntelligenceSession();
  assert.equal(first, second);
  assert.equal(first?.role, "customer");

  store.set(
    key,
    JSON.stringify({
      role: "officer",
      email: "officer@gmail.com",
      signedInAt: "2026-10-25T01:00:00.000Z",
    }),
  );
  const updated = readMockLandIntelligenceSession();
  const updatedAgain = readMockLandIntelligenceSession();
  assert.notEqual(updated, first);
  assert.equal(updated, updatedAgain);
  assert.equal(updated?.role, "officer");

  store.set(key, "{not-json");
  assert.equal(readMockLandIntelligenceSession(), null);
  assert.equal(store.has(key), false);
  assert.equal(readMockLandIntelligenceSession(), null);
});
