"""Simulated-data v3 candidate experiment for the completed-workflow anomaly model.

SCOPE AND LIMITS
  * Population: data/simulated_workflow_v3 (generator-made, seeded, NOT departmental data).
    Labels are generator scenario labels, not findings of misconduct or non-compliance.
    Results here are simulated held-out performance, not real-world accuracy.
  * v1 is frozen and untouched. Nothing under data/synthetic_workflow_v1, bundles/ or
    evaluations/synthetic_held_out_test_v1 is read for fitting or modified.
  * Fitting uses splits/X_train.csv (reference-normal only).
  * Feature set, threshold rule and detector variant are chosen on VALIDATION only.
  * The choice is written to frozen_choice.json BEFORE the test split is opened.
  * The test split is scored once. An existing output directory is rejected.
  * The author of this script also wrote the generator; that is a disclosed limitation.

Run from StateLandGovernance/src/Modules/GovernanceIntelligence/ML:
    python anomaly_detection/experiments/v3_candidate.py
"""

from __future__ import annotations

import hashlib
import json
import platform
import re
import sys
from pathlib import Path

import numpy as np
import pandas as pd
import sklearn
from sklearn.ensemble import IsolationForest
from sklearn.metrics import average_precision_score, roc_auc_score

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "data" / "simulated_workflow_v3"
OUT = ROOT / "evaluations" / "simulated_v3_candidate"

IF_PARAMS = dict(n_estimators=200, max_samples="auto", max_features=1.0, contamination="auto", bootstrap=False)
PRIMARY_SEED = 42
STABILITY_SEEDS = list(range(20))
QUANTILES = [0.90, 0.925, 0.95, 0.975, 0.99]
LOW_DAYS, HIGH_DAYS = 14.0, 60.0
SUFFIX = re.compile(r"\s*\((?:Repeated|Re-submission|Correction Requested)\)\s*$")

BASE9 = ["event_count", "elapsed_days", "max_gap_hours", "mean_gap_hours", "unique_activities",
         "repeated_activity_count", "resource_handoffs", "institution_switches", "distinct_resources"]
RATES = ["repeat_rate", "handoff_rate", "switch_rate", "res_per_event"]
GAP_SHAPE = ["gap_cv", "max_over_mean", "gap_median_hours"]
COMPACT = ["event_count", "elapsed_days", "max_gap_hours", "mean_gap_hours",
           "repeat_rate", "handoff_rate", "switch_rate", "gap_cv"]
# Five sets fixed in advance, to limit selection on the validation split.
FEATURE_SETS = {
    "A_base9": BASE9,
    "B_base9_plus_rates": BASE9 + RATES,
    "C_base9_plus_rates_plus_gapshape": BASE9 + RATES + GAP_SHAPE,
    "D_compact_structure": COMPACT,
    "E_compact_plus_markers": COMPACT + ["marker_rate", "unique_activities"],
}


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def extra_features(event_log: pd.DataFrame) -> pd.DataFrame:
    rows = {}
    for case_id, g in event_log.groupby("case_id", sort=False):
        g = g.sort_values("event_seq")
        t = pd.to_datetime(g["timestamp"]).to_numpy()
        gaps = np.diff(t).astype("timedelta64[s]").astype(float) / 3600.0
        acts = g["activity_canonical"].tolist()
        raw = g["activity"].tolist()
        res = list(zip(g["institution"], g["resource"]))
        n = len(g)
        mean_gap = gaps.mean()
        rows[case_id] = {
            "repeat_rate": (n - len(set(acts))) / n,
            "handoff_rate": sum(a != b for a, b in zip(res, res[1:])) / (n - 1),
            "switch_rate": sum(a[0] != b[0] for a, b in zip(res, res[1:])) / (n - 1),
            "res_per_event": len(set(res)) / n,
            "gap_cv": gaps.std() / mean_gap if mean_gap > 0 else 0.0,
            "max_over_mean": gaps.max() / mean_gap if mean_gap > 0 else 0.0,
            "gap_median_hours": float(np.median(gaps)),
            "marker_rate": sum(SUFFIX.search(a) is not None for a in raw) / n,
        }
    return pd.DataFrame.from_dict(rows, orient="index")


def load_split(name: str, extras: pd.DataFrame):
    X = pd.read_csv(DATA / "splits" / f"X_{name}.csv")
    keys = pd.read_csv(DATA / "splits" / f"keys_{name}.csv")
    if name == "train":
        meta = keys.assign(simulated_anomaly_label=0, perturbation_type="none", severity_band="n/a")
    else:
        meta = pd.read_csv(DATA / "splits" / f"y_{name}.csv")
        assert (keys["case_id"].values == meta["case_id"].values).all(), "row misalignment"
    assert len(X) == len(keys)
    full = pd.concat([X.reset_index(drop=True), extras.loc[keys["case_id"]].reset_index(drop=True)], axis=1)
    return full, meta.reset_index(drop=True)


def scores_for(train: pd.DataFrame, cols: list[str], seed: int, *sets: pd.DataFrame):
    model = IsolationForest(random_state=seed, **IF_PARAMS).fit(train[cols])
    return [-model.score_samples(s[cols]) for s in sets]


def duration_flag(frame: pd.DataFrame) -> np.ndarray:
    d = frame["elapsed_days"].to_numpy()
    return (d > HIGH_DAYS) | (d < LOW_DAYS)


def confusion(y: np.ndarray, flagged: np.ndarray) -> dict:
    tp = int((flagged & (y == 1)).sum()); fp = int((flagged & (y == 0)).sum())
    fn = int((~flagged & (y == 1)).sum()); tn = int((~flagged & (y == 0)).sum())
    p = tp / (tp + fp) if tp + fp else 0.0
    r = tp / (tp + fn) if tp + fn else 0.0
    f1 = 2 * p * r / (p + r) if p + r else 0.0
    spec = tn / (tn + fp) if tn + fp else 0.0
    return {"tp": tp, "fp": fp, "fn": fn, "tn": tn, "precision": round(p, 4), "recall": round(r, 4),
            "f1": round(f1, 4), "accuracy": round((tp + tn) / len(y), 4),
            "balanced_accuracy": round((r + spec) / 2, 4)}


def per_group(meta: pd.DataFrame, flagged: np.ndarray, col: str) -> dict:
    out = {}
    anomalies = meta[meta["simulated_anomaly_label"] == 1]
    for key, idx in anomalies.groupby(col).groups.items():
        out[str(key)] = {"n": int(len(idx)), "flagged": int(flagged[list(idx)].sum())}
    return out


def detector_flags(variant: str, score: np.ndarray, threshold: float, frame: pd.DataFrame) -> np.ndarray:
    flagged = score > threshold
    return flagged | duration_flag(frame) if variant == "if_plus_duration_rule" else flagged


def main() -> int:
    # --dry-run <dir>: exercises every code path with the VALIDATION split standing in for test,
    # writing to <dir>. The sealed test split is never opened in a dry run.
    out_dir, test_name = OUT, "test"
    if "--dry-run" in sys.argv:
        out_dir, test_name = Path(sys.argv[sys.argv.index("--dry-run") + 1]), "validation"
    if out_dir.exists():
        print("Refusing to overwrite an existing output directory.", file=sys.stderr)
        return 2
    event_log = pd.read_csv(DATA / "prepared" / "event_log.csv")
    extras = extra_features(event_log)
    train, _ = load_split("train", extras)
    val, val_meta = load_split("validation", extras)
    yv = val_meta["simulated_anomaly_label"].to_numpy()
    normal_v = yv == 0

    # ---- 1. feature-set selection on VALIDATION only ----
    selection = {}
    for name, cols in FEATURE_SETS.items():
        ap, auc = [], []
        for seed in STABILITY_SEEDS:
            (sv,) = scores_for(train, cols, seed, val)
            ap.append(average_precision_score(yv, sv)); auc.append(roc_auc_score(yv, sv))
        selection[name] = {"n_features": len(cols), "val_ap_mean": round(float(np.mean(ap)), 4),
                           "val_ap_sd": round(float(np.std(ap)), 4), "val_auroc_mean": round(float(np.mean(auc)), 4)}
    chosen = max(selection, key=lambda k: selection[k]["val_ap_mean"])
    cols = FEATURE_SETS[chosen]

    # ---- 2. threshold quantile and detector variant on VALIDATION only ----
    (sv,) = scores_for(train, cols, PRIMARY_SEED, val)
    grid = []
    for variant in ("if_only", "if_plus_duration_rule"):
        for q in QUANTILES:
            thr = float(np.quantile(sv[normal_v], q))
            grid.append({"variant": variant, "quantile": q, "threshold": round(thr, 6),
                         **confusion(yv, detector_flags(variant, sv, thr, val))})
    # Selection rule (validation only): among settings meeting BOTH project targets
    # (precision >= 0.80 and recall >= 0.85) take the highest F1; if none meets both, highest F1.
    # Revision note: the first dry run used plain max-F1; the rule was changed to this
    # target-constrained form after reading the VALIDATION grid. The test split was not opened.
    meets = [g for g in grid if g["precision"] >= 0.80 and g["recall"] >= 0.85]
    best = max(meets or grid, key=lambda g: (g["f1"], g["precision"]))
    frozen = {"feature_set": chosen, "features": cols, "threshold": best["threshold"],
              "threshold_rule": f"validation reference-normal quantile {best['quantile']}",
              "variant": best["variant"], "validation_at_choice": best,
              "feature_set_selection_validation": selection, "validation_grid": grid,
              "selection_rule": "highest F1 among settings meeting precision>=0.80 and recall>=0.85 on validation; else highest F1", "rule_revised_after_reading_validation_grid": True, "primary_seed": PRIMARY_SEED, "if_params": IF_PARAMS,
              "baseline_for_comparison": "A_base9 with the v1 rule (validation reference-normal 0.95 quantile)"}
    out_dir.mkdir(parents=True)
    (out_dir / "frozen_choice.json").write_text(json.dumps(frozen, indent=2), encoding="utf-8")
    frozen_hash = sha256(out_dir / "frozen_choice.json")

    # ---- 3. open the sealed test split ONCE ----
    test, test_meta = load_split(test_name, extras)
    yt = test_meta["simulated_anomaly_label"].to_numpy()
    (st_c,) = scores_for(train, cols, PRIMARY_SEED, test)
    flag_c = detector_flags(best["variant"], st_c, best["threshold"], test)
    flag_c_if = st_c > best["threshold"]
    result_c = {**confusion(yt, flag_c), "auroc_if_score": round(float(roc_auc_score(yt, st_c)), 4),
                "average_precision_if_score": round(float(average_precision_score(yt, st_c)), 4),
                "per_type": per_group(test_meta, flag_c, "perturbation_type"),
                "per_severity": per_group(test_meta, flag_c, "severity_band")}
    result_c_if_only = {**confusion(yt, flag_c_if), "per_type": per_group(test_meta, flag_c_if, "perturbation_type")}

    base_cols = FEATURE_SETS["A_base9"]
    (sv_b,) = scores_for(train, base_cols, PRIMARY_SEED, val)
    thr_b = float(np.quantile(sv_b[normal_v], 0.95))
    (st_b,) = scores_for(train, base_cols, PRIMARY_SEED, test)
    flag_b = st_b > thr_b
    result_b = {"threshold": round(thr_b, 6), **confusion(yt, flag_b),
                "auroc": round(float(roc_auc_score(yt, st_b)), 4),
                "average_precision": round(float(average_precision_score(yt, st_b)), 4),
                "per_type": per_group(test_meta, flag_b, "perturbation_type")}

    ap_seeds = []
    for seed in STABILITY_SEEDS:
        (s_t,) = scores_for(train, cols, seed, test)
        ap_seeds.append(average_precision_score(yt, s_t))

    pred = pd.DataFrame({"case_id": test_meta["case_id"], "label": yt, "type": test_meta["perturbation_type"],
                         "if_score": st_c, "flagged_chosen": flag_c.astype(int), "flagged_baseline_A": flag_b.astype(int)})
    pred.to_csv(out_dir / "test_predictions.csv", index=False)
    results = {
        "status": "simulated-data candidate; v1 unchanged and remains the frozen baseline",
        "disclosure": ("Generator-made population; scenario labels only; not real-world accuracy; the experiment author "
                       "also wrote the generator."),
        "frozen_choice_sha256": frozen_hash, "test_scored_once": test_name == "test", "split_scored_as_test": test_name,
        "data_sha256": {p.name: sha256(p) for p in sorted((DATA / "splits").glob("*.csv"))},
        "chosen": {"feature_set": chosen, "variant": best["variant"], "threshold": best["threshold"]},
        "test_chosen_detector": result_c, "test_chosen_if_only_view": result_c_if_only,
        "test_baseline_A_base9_v1_rule": result_b,
        "test_ap_over_20_seeds": {"mean": round(float(np.mean(ap_seeds)), 4), "sd": round(float(np.std(ap_seeds)), 4)},
        "targets": {"precision": 0.80, "recall": 0.85},
        "environment": {"python": platform.python_version(), "scikit_learn": sklearn.__version__,
                        "numpy": np.__version__, "pandas": pd.__version__},
    }
    (out_dir / "v3_candidate_results.json").write_text(json.dumps(results, indent=2), encoding="utf-8")
    print(json.dumps({"chosen": results["chosen"], "validation": {k: best[k] for k in ("precision", "recall", "f1")},
                      "test": {k: result_c[k] for k in ("precision", "recall", "f1", "accuracy", "auroc_if_score")},
                      "baseline_A_test": {k: result_b[k] for k in ("precision", "recall", "f1", "accuracy")}}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
