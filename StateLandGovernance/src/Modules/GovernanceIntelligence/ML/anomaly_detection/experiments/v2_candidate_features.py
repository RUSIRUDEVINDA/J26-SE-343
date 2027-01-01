"""Synthetic-only v2 candidate experiment for the completed-workflow anomaly model.

Purpose: test whether process-structure features (rework and hand-over RATES, gap
shape) separate the controlled synthetic perturbations better than the frozen v1
nine-feature set, WITHOUT touching v1.

Rules this script enforces (same discipline as v1):
  * Fits only on splits/X_train.csv (generator-designated reference cases).
  * Feature-set selection and the threshold use VALIDATION only.
  * The test split is scored ONCE, after the choice is frozen.
  * Output goes to a NEW directory; an existing directory is rejected.
  * No file under data/, bundles/ or evaluations/synthetic_held_out_test_v1/ is modified.

Disclosure: the v1 test split was already scored once for v1, and the v1 per-type
misses on test were looked at before this experiment was designed. Feature design
here is therefore justified from VALIDATION only, but the test split is not a
fully untouched holdout for this research line. A fresh synthetic release with a
new seed (or real traces) is needed for a clean final claim.

These are synthetic scenario labels, not corruption or misconduct labels.

Run from StateLandGovernance/src/Modules/GovernanceIntelligence/ML:
    python -m anomaly_detection.experiments.v2_candidate_features
"""

from __future__ import annotations

import hashlib
import json
import platform
import sys
from pathlib import Path

import numpy as np
import pandas as pd
import sklearn
from sklearn.ensemble import IsolationForest
from sklearn.metrics import average_precision_score, roc_auc_score

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "data" / "synthetic_workflow_v1"
OUT = ROOT / "evaluations" / "synthetic_v2_candidate"

IF_PARAMS = dict(n_estimators=200, max_samples="auto", max_features=1.0,
                 contamination="auto", bootstrap=False)
PRIMARY_SEED = 42            # same seed as v1
STABILITY_SEEDS = list(range(20))
THRESHOLD_QUANTILE = 0.95    # same rule as v1: validation reference-normal 95th percentile

BASE9 = ["event_count", "elapsed_days", "max_gap_hours", "mean_gap_hours", "unique_activities",
         "repeated_activity_count", "resource_handoffs", "institution_switches", "distinct_resources"]
RATES = ["repeat_rate", "handoff_rate", "switch_rate", "res_per_event"]
GAP_SHAPE = ["gap_cv", "max_over_mean", "gap_median_hours"]

# Candidate sets are fixed in advance (4 sets) to limit selection on a small validation split.
FEATURE_SETS = {
    "A_v1_base9": BASE9,
    "B_base9_plus_rates": BASE9 + RATES,
    "C_base9_plus_rates_plus_gapshape": BASE9 + RATES + GAP_SHAPE,
    "D_compact_structure": ["event_count", "elapsed_days", "max_gap_hours", "mean_gap_hours",
                            "repeat_rate", "handoff_rate", "switch_rate", "gap_cv"],
}


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def extra_features(event_log: pd.DataFrame) -> pd.DataFrame:
    """Derive rate and gap-shape features from the prepared completed traces."""
    rows = {}
    for case_id, g in event_log.groupby("case_id", sort=False):
        g = g.sort_values("event_seq")
        t = pd.to_datetime(g["timestamp"]).to_numpy()
        gaps = np.diff(t).astype("timedelta64[s]").astype(float) / 3600.0
        activities = g["activity_canonical"].tolist()
        resources = list(zip(g["institution"], g["resource"]))
        n = len(g)
        mean_gap = gaps.mean()
        rows[case_id] = {
            "repeat_rate": (n - len(set(activities))) / n,
            "handoff_rate": sum(a != b for a, b in zip(resources, resources[1:])) / (n - 1),
            "switch_rate": sum(a[0] != b[0] for a, b in zip(resources, resources[1:])) / (n - 1),
            "res_per_event": len(set(resources)) / n,
            "gap_cv": gaps.std() / mean_gap if mean_gap > 0 else 0.0,
            "max_over_mean": gaps.max() / mean_gap if mean_gap > 0 else 0.0,
            "gap_median_hours": float(np.median(gaps)),
        }
    return pd.DataFrame.from_dict(rows, orient="index")


def load_split(name: str, extras: pd.DataFrame) -> tuple[pd.DataFrame, pd.DataFrame]:
    X = pd.read_csv(DATA / "splits" / f"X_{name}.csv")
    if name == "train":
        keys = pd.read_csv(DATA / "splits" / "keys_train.csv")
        meta = keys.assign(synthetic_anomaly_label=0, perturbation_type="none")
    else:
        meta = pd.read_csv(DATA / "splits" / f"y_{name}.csv")
        keys = pd.read_csv(DATA / "splits" / f"keys_{name}.csv")
        assert (keys["case_id"].values == meta["case_id"].values).all(), "row misalignment"
    assert len(X) == len(keys), f"{name}: X/keys length mismatch"
    full = pd.concat([X.reset_index(drop=True), extras.loc[keys["case_id"]].reset_index(drop=True)], axis=1)
    return full, meta.reset_index(drop=True)


def fit_score(train: pd.DataFrame, cols: list[str], seed: int, *score_sets: pd.DataFrame):
    model = IsolationForest(random_state=seed, **IF_PARAMS).fit(train[cols])
    return [-model.score_samples(s[cols]) for s in score_sets]


def per_type_table(meta: pd.DataFrame, flagged: np.ndarray) -> dict:
    out = {}
    anomalies = meta[meta["synthetic_anomaly_label"] == 1]
    for t, idx in anomalies.groupby("perturbation_type").groups.items():
        out[t] = {"n": int(len(idx)), "flagged": int(flagged[list(idx)].sum())}
    return out


def metrics_at(y: np.ndarray, score: np.ndarray, threshold: float) -> dict:
    flagged = score > threshold
    tp = int((flagged & (y == 1)).sum()); fp = int((flagged & (y == 0)).sum())
    fn = int((~flagged & (y == 1)).sum()); tn = int((~flagged & (y == 0)).sum())
    p = tp / (tp + fp) if tp + fp else 0.0
    r = tp / (tp + fn) if tp + fn else 0.0
    f1 = 2 * p * r / (p + r) if p + r else 0.0
    return {"threshold": float(threshold), "tp": tp, "fp": fp, "fn": fn, "tn": tn,
            "precision": round(p, 4), "recall": round(r, 4), "f1": round(f1, 4)}


def main() -> None:
    if OUT.exists():
        raise SystemExit(f"Refusing to overwrite existing output directory: {OUT}")

    event_log = pd.read_csv(DATA / "prepared" / "event_log.csv")
    extras = extra_features(event_log)
    train, _ = load_split("train", extras)
    val, val_meta = load_split("validation", extras)
    test, test_meta = load_split("test", extras)
    yv = val_meta["synthetic_anomaly_label"].to_numpy()
    yt = test_meta["synthetic_anomaly_label"].to_numpy()

    # ---- 1. Selection on VALIDATION only (stability over 20 isolation-forest seeds) ----
    selection = {}
    for name, cols in FEATURE_SETS.items():
        aps, aucs = [], []
        for seed in STABILITY_SEEDS:
            (sv,) = fit_score(train, cols, seed, val)
            aps.append(average_precision_score(yv, sv)); aucs.append(roc_auc_score(yv, sv))
        selection[name] = {"n_features": len(cols),
                           "val_ap_mean": round(float(np.mean(aps)), 4), "val_ap_sd": round(float(np.std(aps)), 4),
                           "val_auroc_mean": round(float(np.mean(aucs)), 4), "val_auroc_sd": round(float(np.std(aucs)), 4)}
    # Choose highest mean validation AP; a tie within 0.005 goes to the smaller feature set.
    best_ap = max(v["val_ap_mean"] for v in selection.values())
    eligible = [k for k, v in selection.items() if best_ap - v["val_ap_mean"] <= 0.005]
    chosen = min(eligible, key=lambda k: selection[k]["n_features"])
    cols = FEATURE_SETS[chosen]

    # ---- 2. Freeze: primary seed, validation-normal p95 threshold (same rule as v1) ----
    sv_v2, = fit_score(train, cols, PRIMARY_SEED, val)
    thr_v2 = float(np.quantile(sv_v2[yv == 0], THRESHOLD_QUANTILE, method="linear"))
    sv_v1, = fit_score(train, BASE9, PRIMARY_SEED, val)
    thr_v1 = float(np.quantile(sv_v1[yv == 0], THRESHOLD_QUANTILE, method="linear"))
    val_report = {
        "v1": {**metrics_at(yv, sv_v1, thr_v1), "per_type": per_type_table(val_meta, sv_v1 > thr_v1)},
        "v2": {**metrics_at(yv, sv_v2, thr_v2), "per_type": per_type_table(val_meta, sv_v2 > thr_v2)},
    }

    # ---- 3. Score TEST once for each (v1 reproduction + v2 candidate) ----
    st_v1, = fit_score(train, BASE9, PRIMARY_SEED, test)
    st_v2, = fit_score(train, cols, PRIMARY_SEED, test)
    test_report = {}
    for tag, st, thr in (("v1", st_v1, thr_v1), ("v2", st_v2, thr_v2)):
        test_report[tag] = {**metrics_at(yt, st, thr),
                            "auroc": round(float(roc_auc_score(yt, st)), 4),
                            "average_precision": round(float(average_precision_score(yt, st)), 4),
                            "per_type": per_type_table(test_meta, st > thr)}
    # Descriptive only (NOT used to choose anything): thresholds from validation normals at other percentiles.
    operating_points = {}
    for q in (0.80, 0.85, 0.90, 0.95):
        t2 = float(np.quantile(sv_v2[yv == 0], q, method="linear"))
        operating_points[f"val_normal_p{int(q * 100)}"] = {"validation": metrics_at(yv, sv_v2, t2),
                                                          "test": metrics_at(yt, st_v2, t2)}
    # Seed stability on test (descriptive).
    stab = []
    for seed in STABILITY_SEEDS:
        s_seed, = fit_score(train, cols, seed, test)
        stab.append(average_precision_score(yt, s_seed))

    OUT.mkdir(parents=True)
    pd.DataFrame({"case_id": test_meta["case_id"], "synthetic_anomaly_label": yt,
                  "perturbation_type": test_meta["perturbation_type"],
                  "v1_score": st_v1, "v2_score": st_v2,
                  "v1_flagged": st_v1 > thr_v1, "v2_flagged": st_v2 > thr_v2}).to_csv(OUT / "test_predictions.csv", index=False)
    result = {
        "status": "synthetic-only candidate experiment; v1 is unchanged and remains the frozen baseline",
        "chosen_feature_set": chosen, "chosen_columns": cols,
        "selection_on_validation_only": selection,
        "threshold_rule": f"validation reference-normal {THRESHOLD_QUANTILE:.2f} quantile (linear), same as v1",
        "validation": val_report, "test_scored_once": test_report,
        "operating_points_descriptive_only": operating_points,
        "test_ap_over_20_seeds": {"mean": round(float(np.mean(stab)), 4), "sd": round(float(np.std(stab)), 4)},
        "targets": {"precision": 0.80, "recall": 0.85},
        "caveats": [
            "Synthetic scenario labels designed by a generator; not corruption or misconduct labels.",
            "Rate features target the kinds of change the generator injects (rework, hand-overs, long gaps); synthetic gains may not transfer to real traces.",
            "Test split was already scored once for v1 and its v1 per-type misses were viewed before this design; use a fresh synthetic release or real traces for a final claim.",
            "Only 1 validation and 2 test excessive_handoffs cases, and 1 repeated_correction_loop case (validation only): per-type claims for these are not supportable.",
            "Validation has 28 anomalies; selection among 4 sets is noisy. Seed stability is reported above.",
        ],
        "environment": {"python": sys.version.split()[0], "scikit_learn": sklearn.__version__,
                        "platform": platform.platform(), "pandas": pd.__version__, "numpy": np.__version__},
        "input_sha256": {p: sha256(DATA / p) for p in
                         ["splits/X_train.csv", "splits/X_validation.csv", "splits/X_test.csv",
                          "splits/y_validation.csv", "splits/y_test.csv", "prepared/event_log.csv"]},
    }
    (OUT / "v2_candidate_results.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({k: result[k] for k in ("chosen_feature_set", "selection_on_validation_only")}, indent=2))
    print("TEST (scored once):", json.dumps(test_report, indent=2))


if __name__ == "__main__":
    main()
