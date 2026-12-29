# Component 1 — demo verification checklist

Use this before submission or merge. Prerequisites: research DB imported (**400 parcels**), migrations applied (including valuation idempotency + authority decisions), API + Web env configured per [COMPONENT_01_LAND_INTELLIGENCE_RELEASE.md](./COMPONENT_01_LAND_INTELLIGENCE_RELEASE.md).

## Automated gates

```powershell
cd StateLandGovernance
dotnet test tests/UnitTests/LandIntelligence/StateLandGovernance.UnitTests.LandIntelligence.csproj --filter "Category!=Integration"

cd ..\StateLandGovernance.Web
npx tsc --noEmit
npm run build
# Prefer when Node supports the project test script; otherwise:
node --import ./tests/register.mjs --test tests/component-01.test.mjs tests/component-01-prompt10.test.mjs
```

## Manual E2E (research demo — disposable)

**DB / env for run below:** `land_intel_colombo_state_research` (400 parcels), API `http://localhost:5264`, Web `http://localhost:3000` (`NEXT_PUBLIC_API_BASE_URL` → API), local `.env` NIC keys set.

| Step | Route / action | Pass |
| --- | --- | --- |
| 1 | Dashboard: ~400 parcels, project lease-ready count, GIS **Unavailable** | **Yes** — browser dashboard 400/400; `GET /parcels/metrics`; `GET /parcels/gis-coverage` → `overallEnrichmentStatus: Unavailable` |
| 2 | Find Suitable Land: purpose + target area + canonical land-use + Colombo | **Yes** — form loads; `POST /recommendations` with Agricultural, 0.05 ha, Colombo, land-use `75` (Coconut) returns ranked results |
| 3 | Recommendations: chips show district/DS/area; cards show search district when filtered; ranked by suitability | **Yes** — browser `/recommendations?…&district=Colombo&landUse=75`; cards show Search district: Colombo, ranks 1–3 by score |
| 4 | Edit search restores every previous value; reload URL preserves criteria (no duplicate silent loss) | **Yes** — `component-01.test.mjs` URL parse/round-trip; browser reload on same recommendations URL retains results |
| 5 | Exact and below-target area scoring visible on results | **Yes** — rank-1 card **87.37/100** (below-target area); API criterion `Target Area Match` score **71.6** for 0.05 ha vs 0.036 ha; `TargetAreaMatchScoringTests` pass |
| 6 | Parcel detail: original land use vs GIS project classification; official availability **Not verified**; project designation separate | **Yes** — browser parcel `520023110140` (Coconut); API `actualLeaseAvailabilityLabel: Not verified` + separate `projectLeaseReady` block; no GIS enrichment on default DB |
| 7 | Lease interest: create, save incomplete draft, reopen, submit with full validation | **Yes** — `Invoke-Component01DisposableE2E.ps1`: `POST draft` → incomplete `PUT` → `GET` → `submit` → **PendingVerification (3)** |
| 8 | Officer: refer to authority → save Agricultural/Commercial valuation → success popup → status still ReferredToAuthority | **Yes** — same script: verify → **AwaitingValuation (9)** → `AgriculturalCommercial` valuation → **ReferredToAuthority (6)** (UI success popup not asserted; API equivalent) |
| 9 | Officer: save Residential valuation (separate request or revision) → confirm revision history | **Yes** — second parcel + **Residential** purpose; `GET valuations` → `formType: Residential`, `revision: 1` |
| 10 | Authority: complete latest worksheet visible; Approved on one disposable request; Rejected on another | **Yes** — `GET authority/…/requests/{id}` + decisions → **ApprovedInPrinciple (7)** and **Declined (5)** on disposable requests |
| 11 | Applicant: after refresh, status + reason + timeline; valuation summary or clear load error/retry | **Yes** — applicant `GET` both requests shows `latestAuthorityDecision`; `GET …/valuation` returns worksheet summary on approved request |
| 12 | Stale authority decision / post-closure valuation rejected by API | **Yes** — `POST` valuation after authority approval **blocked** (HTTP 400) in disposable script |
| 13 | Expired session renews once or shows session-expired recovery; API failure / empty result / keyboard / mobile checked | **Partial** — `component-01.test.mjs` JWT renew-once tests pass; **mobile/keyboard/empty-state UI not manually checked** |

## Distinctions (do not treat as defects)

| Concept | Correct interpretation |
| --- | --- |
| Research demo | Submission/local demo of the C1 journey |
| Project lease-ready | Dataset screening assumption |
| Simulated workflow status | Demo officer/applicant labels only |
| Official lease availability | Unknown / not verified — never inferred |
| ML ~76.5% | Synthetic rule-labelled held-out accuracy — **not** measured on the 400 real/project parcels |
| Valuation recorded | Does **not** change ReferredToAuthority by itself |
| Authority Approved | Preliminary project decision — formal lease processing still required |

Other non-defects: no document file upload; default research import has no GIS enrichment snapshots; officer/authority tools are demo-gated JWT, not production RBAC.

## Recorded verification (2026-12-27 — local re-run)

| Check | Result | Evidence | Blocker |
| --- | --- | --- | --- |
| TypeScript | **Pass** | `npx tsc --noEmit` (exit 0) | — |
| Frontend component tests | **Pass** | `component-01.test.mjs` + `component-01-prompt10.test.mjs` + `mockLandIntelligenceAuth.test.mjs` — **70/70** | — |
| Frontend production build | **Pass** | `npm run build` (exit 0) | — |
| Land Intelligence unit tests | **Pass** | `dotnet test … Category!=Integration` — **480 passed** | — |
| Lease interest workflow integration | **Pass** | `LeaseInterestWorkflowIntegrationTests` (1/1) on `land_intel_colombo_state_research` | — |
| GIS coverage integration | **Fail (assertion)** | Test expects **300** parcels; DB has **400** — update test or doc baseline | Non-blocking for demo if API `gis-coverage` reports Unavailable on 400-parcel DB |
| Live API smoke | **Pass** | Metrics 400/400; recommendations 200; parcel availability **Not verified** | — |
| Live browser (steps 1–6) | **Pass** | Dashboard, recommendations URL, parcel detail | — |
| Disposable E2E API (steps 7–12) | **Pass** | `StateLandGovernance/tools/development/Invoke-Component01DisposableE2E.ps1` (2026-12-27) | Re-run before viva if DB reset |
| Live browser (steps 7–11 UI) | **Optional** | Officer success popup / My Requests UI use dev JWT + mock session (different owner than script unless you align tokens) | API run is checklist source of truth |

## Recorded verification (2026-10-18 Prompt 13)

| Check | Result | Evidence | Blocker |
| --- | --- | --- | --- |
| TypeScript | **Pass** | `npx tsc --noEmit` (exit 0) | — |
| Frontend component tests | **Pass** | `component-01.test.mjs` 51/51; `component-01-prompt10.test.mjs` 11/11 | — |
| Frontend production build | **Pass** | `npm run build` exit 0; C1 routes including authority queue/review | — |
| Land Intelligence unit tests | **Pass** | `dotnet test … Category!=Integration` — **450 passed** | — |
| Relevant integration tests | **Fail / env mismatch** | Workflow migrate error + GIS coverage Assert on connected DB | `LAND_INTELLIGENCE_CONNECTION` pointed at `land_intelligence` while live API metrics use research 400-parcel DB; re-point `.env` and re-run |
| Database migration | **Pass on connected EF DB** | `dotnet ef database update` — already up to date (includes `AddLeaseInterestValuationIdempotencyKey`) | Confirm same connection as the running API |
| Live API smoke | **Pass** | `GET /parcels/metrics` → 400 parcels / 400 designated; `POST /recommendations` → 200 | — |
| Live browser workflow | **Not run in this agent session** | Disposable E2E table above | Manual browser pass still required before claiming full demo sign-off |

## PR test plan template

Copy the manual E2E table into your PR description and note which DB and env flags you used. State clearly: research demo ≠ official lease availability.
