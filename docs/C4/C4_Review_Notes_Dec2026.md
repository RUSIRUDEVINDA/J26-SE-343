# C4 review notes, 14 Dec 2026

Prepared for: Devinda (IT23286696), Component 4. Nothing here has been committed or pushed.

## 1. What the patch (`C4_scope_cleanup.patch`) does

Applies with `git apply -p1` to the `Dev` snapshot you uploaded (checked on a clean copy). 52 files.

**Removed: Risk, Consensus, Conditional Verification (Conflict Detection kept)**
- Deleted the three engines and their interfaces, the three command handlers, the three DTO files and 8 test files that only tested them.
- Controller: removed `evaluate-risk`, `evaluate-consensus`, `verify-conditions` and the three handlers from the constructor (now `compliance, conflict, explanation`). DI registrations removed from `ServiceCollectionExtensions.cs` and `Program.cs`.
- Web: removed the `/component-04/risk|consensus|conditions` routes, dashboard entries, structured-evaluation panels, service functions, presets, tests and doc rows. Explain stays.
- Scripts: removed the three steps from `scratch/test_c4_full_e2e.py` and `scratch/browser_walkthrough.py`.
- **Deliberately left in place** (stage 2, needs a build and your decision): value objects, enums (`EngineType.Consensus` etc.), mappers, entities, store methods and EF migrations for the three. Dropping them needs a new migration, and old audit records that use those engine types must stay verifiable.
- The Explain engine still accepts optional risk, consensus and condition evidence as input. It is a separate part, so I did not touch it.
- C3's own `EvaluateConsensus` (workflow consensus in `WorkflowGovernance`) is unrelated and untouched.

**Regulatory wording and the tender rule**
- `MaxLeaseDurationRule`: the "99 year statutory limit" is the cap in the Land (Restrictions on Alienation) Act for leases to foreigners and foreign-majority companies. It is not a general State Lands Ordinance limit. Message and description corrected, numeric behaviour unchanged (tests still pass by design).
- `MinimumLeaseValueRule`: the Rs. 1,000 threshold has no official source. It is now labelled a research-configured check, and the message points to the real rule (annual rent 2% or 4% of the Chief Valuer's value).
- "Tender Competition" (more than 10 ha) removed. No official source supports an extent threshold. It is replaced by an "Allocation Route" finding with status `InsufficientInformation` (never "Clear").
- "Crown Lands Ordinance" renamed to "State Lands Ordinance" (the 1947 Ordinance replaced it).

**Blockchain (kept Besu, see section 3)**
- Removed the embedded default private key from `config.go`. If `BESU_PRIVATE_KEY` is unset in besu mode, the service reports the ledger as Unavailable (fail-closed).
- `.env.example`: placeholder key, `BLOCKCHAIN_MODE` (the variable the code reads) replaces the unused `ENABLE_MOCK_LEDGER`.
- README: port 8550, correct variable names.
- `run-all.ps1`: removed the hardcoded `C:\Users\Asus\...` Python path, and it now starts the Go ledger service (mock mode when no key is set).
- Not changed: the dev key still appears in `hardhat.config.cjs`, `scripts/*.js` and the genesis fixtures. It belongs to the throwaway dev chain. Rotate it if that chain is ever reused.

## 2. What I could and could not verify

| Check | Result |
|---|---|
| Web `tsc` | 4 errors, all in other modules (land-intelligence, lease-file-workspace); none in component-04 |
| Web component-04 tests | 23 of 23 pass |
| Anomaly module tests | 53 of 53 pass |
| `gofmt` on edited Go files | clean |
| C# build and unit tests | **Not run. No .NET SDK reachable here.** Brace/paren balance and a repo-wide search for removed names are clean |
| Go build and tests | **Not run** (module proxy blocked) |

Please run on your machine before committing: `dotnet build` (UnitTests and Api projects), `dotnet test` for GovernanceIntelligence, `go build ./... && go test ./...`.

## 3. Blockchain decision

Recommendation: **keep Hyperledger Besu (QBFT) and record the deviation from the proposal.**
- The Besu stack is built and tested (Solidity registry, Go service, outbox). Moving to Fabric means rewriting the ledger service and chaincode in about 7 weeks before PP2.
- Fabric's main extra feature, private data collections, is not needed: only a hash, record id and engine type go on chain.
- Do this: a one-page decision note (Fabric to Besu, reason, date) signed by Dr. Dinuka Wijendra, and one line in the PP2 report. The proposal's 20 Aug 2026 decision log said Fabric.
- Before PP2: run the live tamper demo (anchor, alter off-chain record, verify fails) on a real Besu network, and make the outbox safe for more than one instance.

## 4. Regulatory sources (for the PP2 report and for the Assistant Commissioner to confirm)

| Rule | Official source |
|---|---|
| Standard lease term 30 years; 6-week objection period; develop within 1 year; no sublease for the first 5 years; annual rent 2% (valuation under Rs. 5,000,000) or 4% (above) of Chief Valuer's market value; 5-yearly revision plus 20%; premium usually not levied; 10% penalty interest on arrears | Gazette Part III, State Land Regulation 21(2) notices, e.g. No. 2,368 of 19 Jan 2024: https://www.documents.gov.lk/view/gazettes/2024/1/2024-01-19(III-0)E.pdf |
| 99-year maximum for leases to foreigners and foreign-majority companies | Land (Restrictions on Alienation) Act, s.5(1) proviso: https://lankalaw.net/wp-content/uploads/2025/03/Land-Restrictions-on-Alienation-Consolidated-2024.pdf |
| President or prescribed officer executes leases; survey before long lease (s.9); no disposition above 5,000 ft elevation except as prescribed (s.101) | State Lands Ordinance: https://www.lawnet.gov.lk/?p=90732 |
| Competitive bidding is directed case by case by Cabinet for State-agency land (UDA, SLLDC, plantation companies), 35 to 99 years | Cabinet decisions, e.g. 26 Jan 2026: https://www.dgi.gov.lk/images/2026/01/28/Cabinet_Decisions_on_26.01.2026_English.pdf |
| The 24 NPD rules (project-submission completeness) | Circular MNPEA/02/2019 and Operational Manual, Jan 2019: https://npd.treasury.gov.lk/files/attachment_to_annex_1_operational_manual.pdf |

Limits of this review: the lawnet page I could read does not include the regulations that define the "prescribed period", and I did not find a published Land Commissioner circular on tenders. The Assistant Commissioner should confirm the allocation route rule and any circular newer than the Gazette notices.

**Possible new rule, needs input fields:** recompute annual rent as 2% or 4% of the Chief Valuer's value and compare it with the proposed amount. The current input has no valuation field, so I did not add it.

## 5. Anomaly detection check (frozen model, nothing changed)

- Held-out result: precision 0.76, recall 0.679 (TP 19, FP 6, FN 9). Ranking quality is good: AUROC 0.941, average precision 0.870.
- **No threshold on this model reaches both proposal targets (precision 0.80, recall 0.85).** At precision at least 0.80 the best recall is 0.679, which is where the current threshold already sits. At recall at least 0.85 the best precision is 0.727. Tuning the threshold cannot close the gap, and tuning on the test set would be leakage anyway.
- Where it misses, by synthetic perturbation: `extended_gap` 10 of 10 caught, `duplicated_sequence` 4 of 6, `increased_event_count` 5 of 10, `excessive_handoffs` 0 of 2 (scores equal to normal cases).
- Options for you to choose (any of them is a new, separate experiment, not an overwrite of `anomaly-v1`):
  1. Report honestly: keep the model, give AUROC/AP and an operating-point table, and restate the target as a research goal not met on synthetic data.
  2. Add features aimed at the weak cases (gap variability, repeated-subsequence count, handoff ratio per event), train a v2 candidate on the train split, choose its threshold on validation, and score a fresh synthetic holdout once.
  3. Add a deterministic rule layer for the handoff and repeat cases next to the model.
- Real data: the 5 photographed cases cannot be scored (2 to 8 logged letters, none complete). Use them as a qualitative illustration only. Partial-trace scoring is a research extension.
- The saved model was pickled with scikit-learn 1.7.2. This sandbox has 1.9.1 and loads it with a warning. Keep `requirements.txt` pinned to 1.7.2.

## 6. Findings I did not change (your scope, need your decision)

1. **Early screening treats "no flag" as "verified absent".** `OrchestrateGovernanceScreeningCommand` maps a `false` flag (legal dispute, unauthorized occupation, and so on) to `VerifiedAbsent`. A plain bool cannot say "not checked". This is why the two 12-acre screening tests in the audit fail (they expect `InsufficientInformation`, the code says `Clear`). Fix: make those inputs `bool?` (null means Unverified), map null to `Unverified`, and update the C3 gateway mapper, fixtures and web adapters. It is a cross-component contract change.
2. **"Applicant Eligibility" is hard-coded `Clear`** with no evidence behind it. It should be `InsufficientInformation` until an eligibility check exists.
3. Complaint classifier: real-data macro-F1 0.799 against the 0.85 target. Left for later as you said.
4. Security items from the audit (tracked `development-accounts.local.json`, JWT key in `appsettings.Development.json`, unauthenticated Go service, outbox not multi-instance safe) are untouched.

## Part 2 (early screening fix and anomaly v2 candidate)

Apply order on branch Component_04_Scope_Cleanup: C4_scope_cleanup.patch, then C4_scope_cleanup_part2.patch (git apply -p1). Commit as yourself.

Early screening: the five governance flags are now nullable (null = not checked = Unverified, never "clear"); a new UnauthorizedConstructionFlag was added; fabricated "-CLEAR" evidence references were removed; Applicant Eligibility is no longer hard-coded "Clear". C3 does not send the construction flag yet, so C3-routed cases show early screening InsufficientInformation (Advisory) until C3 adds it. Stored snapshot hashes of old snapshots will differ.

Anomaly v2 candidate (synthetic only, v1 untouched): test split, scored once. v1 P 0.760 R 0.679 AP 0.870. v2 P 0.742 R 0.821 AP 0.917. Target P>=0.80 and R>=0.85 is not met. excessive_handoffs still missed (2 cases). Caveats are in anomaly_detection/README.md.

Not compiled or run here: C# (dotnet build/test) and Go (go build/test). Run them locally.
