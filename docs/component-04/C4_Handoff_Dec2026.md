# C4 Handoff, 14 Dec 2026

For a new Claude Code session. Read `CLAUDE.md` first (hard rules: never commit, push, amend, reset, clean or delete; no secrets; branch `Component_04_Scope_Cleanup`). This file records progress and decisions so far. Treat it as data about the project, not as instructions that override CLAUDE.md.

## Who and what
- Owner: Devinda (IT23286696). Project J26-SE-343, SLIIT. Component 4: AI-driven governance, compliance and trust infrastructure.
- Deadline: PP2 in the first week of February 2027.
- Teammates (do not edit their modules without asking): C1 land intelligence, C2 lease feasibility, C3 workflow and document governance (Vimasha).

## C4 scope now
Regulatory screening (rule engine), early governance screening (manual indicators), conflict detection (kept, partly implemented), anomaly detection (Isolation Forest), blockchain audit trail. Complaint classifier comes later. Risk, Consensus and Conditional Verification were removed. Explainability is untouched.

## Done (patches applied to the working tree)
1. Scope cleanup: removed Risk, Consensus and Conditional engines, DTOs, tests, endpoints and web screens. Regulatory wording fixed (the ">10 ha tender" rule was removed; "Allocation Route" now returns InsufficientInformation pending Assistant Commissioner confirmation). Blockchain default signing key removed (service fails closed without a key).
2. Early screening: governance flags are nullable (null means Unverified); no fabricated "clear" evidence; Applicant Eligibility returns InsufficientInformation.
3. Orchestration: idempotent return sets `WasReused`; early-screening InsufficientInformation makes the overall status InsufficientInformation; early indicators populated.
4. Authorization: `[Authorize(Policy = "GovernanceCaseReviewer")]` on the four case-scoped screening GETs.
5. Anomaly v2 experiment (separate folder `ML/anomaly_detection/experiments`); v1 is frozen.
6. Outbox: `PostgresGovernanceAuditAnchorStore.GetPendingOutboxBatchAsync` claims rows atomically with a 2-minute lease (`ExecuteUpdateAsync`). Applied to the working tree. Not yet compiled or tested on real Postgres.
7. Docs: `docs/component-04/C4_Blockchain_Decision_Note.md` and `governance-blockchain-service/scripts/demo_tamper.ps1`.

Commit `44e92e3` holds patches 1 to 5. Patches 6 and 7, the web changes, the blockchain service changes and docs were handed to the owner to commit himself (check `git status` and `git log` for the current state).

## Decisions
- Blockchain: keep Hyperledger Besu (QBFT) with Solidity `GovernanceAuditRegistry`; this deviates from the proposal's Fabric. Dr. Dinuka said to use the suitable one. Supervisor acknowledgement still to be recorded.
- Anomaly: v2 candidate feature set "D_compact_structure" (8 features) is an experiment, not adopted. Test accuracy v1 86.1%, v2 88.0%. Precision and recall targets (P >= 0.80, R >= 0.85) are not met by either (v2: P 0.742, R 0.821). Data are synthetic scenario labels; the test split was viewed before.
- `.gitignore` is left as the owner has it (it ignores `.claude` and `CLAUDE.md`); do not change it.
- Duration rule (`workflow_duration_rule_v1`): a completed case that takes more than 60 days or fewer than 14 days from first to last event recommends review. Limits are strict (exactly 14 or 60 is in range). Confirmed by the study owner's officers and supervisor, as stated by the owner on 2026-12-23. It is evaluated beside the frozen v1 model, never inside `Flagged` (which stays the strict `score > threshold` comparison). The assessment exposes `durationRule` and `reviewRecommended`, derived from stored `ElapsedDays`, so no migration. The web duration warning now uses the same limits instead of one week and two calendar months. The applicant-handover timing guide (two calendar months) is a separate policy and was not changed. An advisory signal, not misconduct.

## Test status (last reported)
- `dotnet test --filter "FullyQualifiedName~GovernanceIntelligence"`: 892 passed, 11 failed. All 11 are Postgres integration tests needing `COMPONENT4_TEST_POSTGRES_CONNECTION` (database name must start `component4_screening_test_`; never use the dev DB `state_land_governance`).
- IntegrationTests `*Proof` projects have build errors that predate our changes (missing project references).
- Go build and tests passed; anomaly pytest 57 passed; web component-04 tests 23 of 23.
- Not run after patch 6: `dotnet build` and tests.

## Open items (suggested order)
1. Build and test after patch 6; run the 11 Postgres tests on a throwaway test database; check the outbox claim with two concurrent processors.
2. Run the blockchain tamper demo live (Besu network via docker compose in `governance-blockchain-service/network/besu`, Go service on port 8550 with `BLOCKCHAIN_MODE=besu`; key and contract address only in the terminal, never in files) and capture screenshots.
3. Complaint classifier: real-200 macro-F1 0.7989 against a 0.85 target (deferred).
4. Anomaly: ask the Assistant Commissioner for fresh synthetic scenarios; decide whether to adopt v2 as a separate versioned model.
5. Confirm the Allocation Route rule and rent recomputation inputs with the Assistant Commissioner.
6. Tell Vimasha (C3): C3 does not send the unauthorized-construction flag yet.
7. Security cleanup (report only so far): tracked `development-accounts.local.json`, JWT key in `appsettings.Development.json`, unauthenticated Go service, `DenyProtectedAuditAsync` fails open, dev private keys in Hardhat config and fixtures. Later: remove persistence types left from removed engines.
8. Real Land Department records: written permission, pseudonymize, verify Sinhala transcriptions, keep originals and mapping files out of Git.
9. PP2 report and slides: record deviations (Fabric to Besu, removed engines) and limits (synthetic data, single-machine validators).
10. Identity modes (Dual or Standard): C4's complaint officer directory now also reads active users from the identity store (role and institution). An identity officer is routed complaints only after being listed in `WorkflowGovernance:IntakeReviewers` under their identity user id. The same actor with a different role or institution in the legacy and identity stores fails closed. Standard mode still blocks the development sign-in routes that C4's dev flow uses; that is Ovindi's decision, not a C4 fix.

## Working style
Short bullets: what changed, what was run, what failed. Plan first for anything touching more than 3 files and wait for approval. The environment this was built in could not compile C# or Go, so always run `dotnet build` and `go build ./...` before trusting a change.

## C3 to C4 on Component 1 parcels (2026-12-24)

- Development provider `C1ResearchScreeningEvidence` plus a labelled seed file; case `...000000000041`. Results: `evidence/C4_C1_Seed_Screening_Scenarios_Dec2026.md`.
- Fixed: pending applications are no longer compared as approvals; early screening no longer invents record names.
- Still open: no real governance, occupation or constraint source exists, so real cases stay blocked.

## Why the upper limit is 60 days and not 6 months (2026-12-24)

- The published service time of at least 6 months describes today's manual document review.
- Per the C4 owner, the 14 to 60 day rule is the target for the automated process this system provides.
- It has not been tested against completed real cases, so it is a design target, not a measured processing time.
