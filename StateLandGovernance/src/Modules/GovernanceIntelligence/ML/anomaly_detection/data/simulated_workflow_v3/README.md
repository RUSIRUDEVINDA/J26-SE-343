# Simulated workflow dataset v3

**Origin: simulated.** Produced by `generate_simulated_v3.py` (seed 20261224). It is not actual departmental data and holds no real person, parcel or officer. Every row records `record_origin = simulated_by_generate_simulated_v3`. Labels are generator scenario labels; an anomaly label is not a finding of misconduct or legal non-compliance. Results on this data are simulated held-out performance, not real-world accuracy. The same author wrote the generator and the candidate experiment.

## Why it exists
The v1 population arrived without a generator, so no unspent test split could be made from it. v1 stays frozen and untouched.

## Duration rules (supplied by the study owner; official source still to be cited)
- Whole-case elapsed time over 60 days is anomalous (`extended_duration`).
- Whole-case elapsed time under 14 days is anomalous (`rushed_duration`).
- Reference-normal cases are generated 14.5 to 59.5 days; extended cases are at least 60.5 and rushed cases at most 13.5, so no label sits on a limit.
- The other four types keep normal elapsed time, so duration does not decide their labels.

The v1 population does not follow these rules (71% of its reference-normal cases exceed 60 days), so v1 and v3 use different definitions and are not comparable.

## Population
1,888 cases: 1,600 reference-normal and 48 of each anomaly type (`extended_duration`, `rushed_duration`, `excessive_handoffs`, `repeated_correction_loop`, `duplicated_sequence`, `increased_event_count`). Severity bands (mild, moderate, severe) are recorded for anomalies. Benign look-alikes are labelled normal and listed in `benign_variation`: one re-submission, an extra clearance, slow-but-legal and fast-but-legal cases.

## Splits
| Split | Normal | Anomalous | Use |
|---|---|---|---|
| train | 800 | 0 | fit only |
| validation | 400 | 144 | feature, threshold and variant choices |
| test | 400 | 144 | sealed; scored once after the choice is frozen |

## Limits
- Timing, hand-off and loop behaviour come from the generator author's assumptions, not observed practice.
- Mild anomalies sit close to benign look-alikes by design; per-type results are on 24 cases each.
- A duration rule applied to a duration-defined label is nearly circular for those two types. Report them separately from the structural types.
