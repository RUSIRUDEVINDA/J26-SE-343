# C3 to C4 screening on Component 1 parcels (development research run, 2026-12-24)

This is a development run with seed data. It is not a result about any real applicant, parcel dispute or lease.

## Where each input came from

| Input | Source |
|---|---|
| Parcel identity, boundary, centroid, area, district, DS division | Component 1 database |
| Parcel boundary overlap (more than 1 m2) | Component 1 database, computed at screening time |
| Open lease-interest requests on the parcel | Component 1 database; these look like development entries |
| Dispute, occupation, objection, inheritance, prior activity, complaints | **Seed** |
| Adjacent leases, spatial constraints | **Seed** (Component 1's constraint tables are empty) |
| Case-to-parcel association | **Seed** |
| Project proposal and verified facts | Component 3's synthetic 12-acre proposal |

Seed file: `src/Api/c1-research-screening.seed.json`. Every finding's source text says which values are seed.

## Results

| Scenario | Overall | Conflict | Early screening | Flagged for review |
|---|---|---|---|---|
| clean-parcel | InsufficientInformation | Clear | InsufficientInformation | none |
| competing-requests | Blocked | Clear | ReviewRequired | Concurrent Applications, MultipleClaimants |
| seeded-dispute | Blocked | Clear | ReviewRequired | Existing Lease Conflict, Complaints, LegalDispute, UnresolvedObjection |
| parcel with no evidence | not screened (HTTP 409) | - | - | missing inputs listed, nothing sent to C4 |

Regulatory screening is InsufficientInformation in all assessed scenarios: the development policy has one research rule and the proposal uses a mock district.

Separately, no two of the 400 Component 1 parcel boundaries overlap by more than 1 m2.

## Defects this run found, both fixed

1. Pending applications were sent to the conflict engine as approvals. The competing-requests parcel reported five conflicts, including Critical duplicate allocation. It now reports none, and the applications are still flagged for review.
2. Early screening wrote record names such as `COURT-REF-DISPUTE` that no source had supplied. It now cites the evidence version.

## Run it again

1. `dotnet run --project tools/ProjectWorkflowProvisioner -- --provision-development-12acre` with `PROVISION_ACTOR_ID` set to the research account's actor id.
2. Sign in as `research` and screen case `de4c0000-0000-4000-8000-000000000041` with one of the parcel ids in the seed file.

## Limits

- Development only. The provider is inactive outside Development and for any other case.
- One synthetic proposal (12 acres) was screened against parcels of different sizes.
- Scenario results show that the pipeline behaves as designed. They are not accuracy figures.

## State land lease rules (added 2026-12-24)

Six advisory checks (`state_land_lease_rules_v1`). None blocks a case. All lease application facts in these scenarios are **seed** values; extent and term are from the verified proposal facts.

| Rule | clean-parcel | competing-requests | seeded-dispute |
|---|---|---|---|
| LEASE-ELIG-001 eligibility | Compliant | Compliant | Compliant |
| LEASE-DOC-001 documents listed | Compliant | Compliant | Compliant |
| LEASE-LIMIT-001 50-acre affidavit | Compliant | Compliant | InsufficientInformation |
| LEASE-EXT-001 over 5 acres | RequiresReview | Compliant | RequiresReview |
| LEASE-ENC-001 encroachment | NotApplicable | NotApplicable | RequiresReview |
| LEASE-TERM-001 30-year term | Compliant | Compliant | Compliant |

Overall results are unchanged from the table above.

Sources: all but the term check come from an undated, unverified copy of the lease service description. Rent and premium rules are not implemented: that copy gives 4% of land value, while the Regulation 21(2) notices recorded in this system give 2% or 4%.
