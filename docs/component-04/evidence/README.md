# Component 4 — blockchain audit trail evidence (21 Dec 2026)

Captured on a single development machine. Hyperledger Besu QBFT, chainId 1337, four
validators in Docker, ledger service in real Besu mode (`blockchainMode=besu`,
`ledgerConnected=true`), registry contract verified by the service at startup.

The registry contract address and the submitter signing key are withheld from these files by
project rule. The signing key never appears in the demonstration output at all — that was
checked, not assumed. Transaction hashes are kept deliberately: they are the public,
independently checkable part of the evidence.

| File | What it is | Good for |
|---|---|---|
| `tamper_demo_20261221.txt` | Verbatim output of `scripts/demo_tamper.ps1`, all nine steps, anchored in block 4430 | The tamper demonstration itself |
| `01-ledger-health.png` | Real browser capture of the ledger health endpoint | Showing the chain is real, not mocked |
| `02-assessments.png` | Governance Intelligence proposals workspace, signed in as a DS officer | The screening entry point |
| `03-anomalies.png` | **Mislabelled in an earlier version: shows a defect, not the anomaly capability.** It is the `/anomalies` route, which fails with "session has expired" because it depends on Component 3 `listCases` (same cause as 04) | Documenting a known limitation |
| `05-post-workflow-timeline.png` | Post-Workflow Anomaly page, 7-event institutional timeline (synthetic demonstration trace) | The anomaly capability, before a run |
| `06-anomaly-analysis-result.png` | Same page after `Run Anomaly Analysis` (`POST officer-assessments/anomaly` returned 200, result saved): advisory flag, nine measured features, acceptable-duration notice. Captured 22 Dec 2026 | The anomaly capability, working |
| `04-verification.png` | Integrity and audit page — **shows a defect, not working evidence** | Documenting a known limitation |

## What the nine steps show

Step 3 anchors a SHA-256 digest (no personal data). Step 4 proves an untampered record
Matches. Step 5 alters one character and gets Mismatch. Step 6 shows an overwrite attempt is
refused on chain. Step 7 shows that re-sending the original anchor is idempotent, so outbox
retries are safe. Step 8 shows a record that was never anchored reports NotAnchored rather
than Mismatch — it is never presented as verified.

A mismatch is an integrity divergence. It is not evidence of misconduct.

## Conflict detection: implemented, tested, and correctly declines on this data

Walked through live on 21 Dec 2026 as a DS officer, using clearly labelled demonstration data
(Early screening `3bd34210`, Regulatory evaluation `016e8d20`): 24 of 24 regulatory findings
addressed with seven clarification requests and three human-review records. None was closed as
clear; findings with insufficient information are never treated as cleared.

The Conflict Detection step then reported, in the engine's own words, that the capability "is not
supported for the available proposal evidence". The engine compares recorded decisions on a common
subject and effective period; it does not inspect land claims or calculate spatial overlaps. It
states that no verified parcel identifier, claims register, boundaries or allocation records are
available, and that "No historical decision comparison is substituted."

So the step shows "Capability limitation" by design, not as a stub. The engine (`GovernanceConflictEngine`,
`DetectConflictsCommand`) is implemented and covered by 79 conflict test cases in
`GovernanceConflictEngineTests` and `DetectConflictsCommandHandlerTests`. It produces a result only when
those inputs exist, which depends on the real Land Department records (handoff item 8: written
permission, pseudonymization). This is a data dependency, not missing code.

## Honest limits

- Single machine, four validators in one Docker network. This is not a distributed trust
  demonstration, and should not be described as one.
- The chain was regenerated on 17 Dec 2026. Anchors recorded before that date, including the
  11 Oct 2026 mismatch, refer to the retired chain and can no longer be verified against it.
- `04-verification.png` shows "Your session has expired and could not be renewed." for a
  signed-in DS officer. That message comes from Component 1's session helper: the page's case
  list calls Component 3's `workflowGovernanceApi.listCases`, which defaults to a Land
  Intelligence auth role that a Component 4 portal session does not hold. It is a cross-module
  integration defect, not a blockchain failure, and it needs C3's owner to resolve.
- No screenshot here is a substitute for the log: the demonstration is an API exercise, and
  `tamper_demo_20261221.txt` is its faithful record.
