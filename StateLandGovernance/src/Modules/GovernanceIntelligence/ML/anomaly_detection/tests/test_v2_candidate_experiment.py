"""Guards for the synthetic v2 candidate experiment (does not alter the frozen v1 baseline)."""
import numpy as np
import pandas as pd

from anomaly_detection.experiments import v2_candidate_features as v2


def _log():
    rows = []
    for cid, resources, hours in (("C1", ["a", "b", "c", "d"], [0, 24, 48, 72]),
                                   ("C2", ["a", "a", "b", "a", "a"], [0, 10, 20, 30, 400])):
        for i, (r, h) in enumerate(zip(resources, hours)):
            rows.append(dict(case_id=cid, event_seq=i, activity_canonical=f"act{i % 3}",
                             institution="I1" if r in "ab" else "I2", resource=r,
                             timestamp=(pd.Timestamp("2025-01-01") + pd.Timedelta(hours=h)).isoformat()))
    return pd.DataFrame(rows)


def test_extra_features_are_finite_and_bounded():
    f = v2.extra_features(_log())
    assert np.isfinite(f.to_numpy()).all()
    for rate in v2.RATES:
        assert (f[rate] >= 0).all() and (f[rate] <= 1).all()


def test_rework_rate_counts_repeated_activities():
    f = v2.extra_features(_log())
    assert f.loc["C1", "repeat_rate"] == 0.25  # 4 events, 3 distinct activities
    assert f.loc["C2", "repeat_rate"] == 0.4   # 5 events, 3 distinct activities


def test_all_feature_sets_use_known_columns_and_v1_set_is_unchanged():
    from anomaly_detection.features import FEATURE_NAMES
    assert v2.BASE9 == list(FEATURE_NAMES)
    known = set(v2.BASE9) | set(v2.RATES) | set(v2.GAP_SHAPE)
    for cols in v2.FEATURE_SETS.values():
        assert set(cols) <= known


def test_output_directory_is_new_and_not_the_v1_evaluation():
    assert v2.OUT.name == "synthetic_v2_candidate"
    assert v2.OUT.name != "synthetic_held_out_test_v1"
