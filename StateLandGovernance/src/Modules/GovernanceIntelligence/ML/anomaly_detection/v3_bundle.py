"""Save, package and verify the workflow anomaly model v3 (simulated data).

The model reproduces the recorded v3 candidate: same training split, seed, features and
threshold. Nothing is re-selected or re-tuned here, and nothing belonging to v1 is touched.
The 60-day / 14-day duration rule is applied by the host application, beside this model.

Build once, from StateLandGovernance/src/Modules/GovernanceIntelligence/ML:
    python -m anomaly_detection.v3_bundle
"""

from __future__ import annotations

import csv
import hashlib
import json
import math
import os
from pathlib import Path
from typing import Any

import joblib
import numpy as np
import sklearn
from sklearn.ensemble import IsolationForest

from .baseline import SCORE_DIRECTION, anomaly_scores
from .bundle import (
    ANOMALY_ROOT,
    ArtifactVerificationError,
    TrustedLocalBundle,
    VerifiedFrozenRun,
    _require_exact_feature_order,
    _require_object,
    _resolve_trusted_path,
    _verify_hash_entry,
    sha256_file,
)
from .features import FEATURE_NAMES, EventRecord, extract_features
from .loader import load_json


BUNDLE_VERSION_V3 = "workflow_anomaly_model_v3"
DATASET_DIRECTORY = ANOMALY_ROOT / "data" / "simulated_workflow_v3"
EVALUATION_DIRECTORY = ANOMALY_ROOT / "evaluations" / "simulated_v3_candidate"
RUN_DIRECTORY = ANOMALY_ROOT / "runs" / "isolation_forest_v3"
BUNDLE_DIRECTORY = ANOMALY_ROOT / "bundles" / BUNDLE_VERSION_V3
BUNDLE_CONFIG_V3 = BUNDLE_DIRECTORY / "local_inference_config.json"
MODEL_FILENAME = "isolation_forest.joblib"
METADATA_FILENAME = "metadata.json"
STRICT_FLAG_RULE = "anomaly_score > threshold"


def _text_sha256(path: Path) -> str:
    """Hash with LF line endings, so a Windows and a Linux checkout agree."""

    return hashlib.sha256(path.read_bytes().replace(b"\r\n", b"\n")).hexdigest()


def _rows(path: Path) -> list[dict[str, str]]:
    with path.open(encoding="utf-8", newline="") as handle:
        return list(csv.DictReader(handle))


def _matrix(path: Path) -> np.ndarray:
    return np.asarray(
        [[float(row[name]) for name in FEATURE_NAMES] for row in _rows(path)], dtype=float
    )


def _check_feature_parity() -> None:
    """The service's own feature extractor must give the values v3 was trained on."""

    traces: dict[str, list[EventRecord]] = {}
    for row in _rows(DATASET_DIRECTORY / "prepared" / "event_log.csv"):
        traces.setdefault(row["case_id"], []).append(
            EventRecord(
                case_id=row["case_id"],
                event_seq=int(row["event_seq"]),
                activity=row["activity"],
                institution=row["institution"],
                resource=row["resource"],
                timestamp_text=row["timestamp"],
                timestamp=_parse_timestamp(row["timestamp"]),
            )
        )
    for split in ("train", "validation", "test"):
        keys = _rows(DATASET_DIRECTORY / "splits" / f"keys_{split}.csv")
        saved = _matrix(DATASET_DIRECTORY / "splits" / f"X_{split}.csv")
        for key, expected in zip(keys, saved, strict=True):
            events = sorted(traces[key["case_id"]], key=lambda event: event.event_seq)
            values = extract_features(events)
            actual = np.asarray([float(values[name]) for name in FEATURE_NAMES])
            if not np.allclose(actual, expected, rtol=0, atol=1e-9):
                raise ArtifactVerificationError(
                    f"feature extractor differs from the v3 {split} split for {key['case_id']}"
                )


def _parse_timestamp(value: str):
    from datetime import datetime

    return datetime.fromisoformat(value)


def build() -> Path:
    """Fit the recorded v3 model, check it reproduces the recorded results, then save it."""

    for directory in (RUN_DIRECTORY, BUNDLE_DIRECTORY):
        if directory.exists():
            raise FileExistsError(f"Refusing to overwrite: {directory}")
    choice = load_json(EVALUATION_DIRECTORY / "frozen_choice.json")
    results = load_json(EVALUATION_DIRECTORY / "v3_candidate_results.json")
    _require_exact_feature_order(choice.get("features"), description="v3 chosen feature order")
    if sklearn.__version__ != results["environment"]["scikit_learn"]:
        raise ArtifactVerificationError("scikit-learn version differs from the recorded v3 run")
    _check_feature_parity()

    splits = DATASET_DIRECTORY / "splits"
    parameters = dict(choice["if_params"], random_state=choice["primary_seed"])
    model = IsolationForest(**parameters).fit(_matrix(splits / "X_train.csv"))
    threshold = float(choice["threshold"])

    # Reproduction check only: the recorded test outcome must come out unchanged.
    scores = anomaly_scores(model, _matrix(splits / "X_test.csv"))
    recorded = _rows(EVALUATION_DIRECTORY / "test_predictions.csv")
    if not np.allclose(scores, [float(row["if_score"]) for row in recorded], rtol=0, atol=1e-12):
        raise ArtifactVerificationError("rebuilt v3 model does not reproduce the recorded scores")
    elapsed = _matrix(splits / "X_test.csv")[:, list(FEATURE_NAMES).index("elapsed_days")]
    flagged = (scores > threshold) | (elapsed > 60.0) | (elapsed < 14.0)
    if [int(value) for value in flagged] != [int(row["flagged_chosen"]) for row in recorded]:
        raise ArtifactVerificationError("rebuilt v3 model does not reproduce the recorded flags")

    RUN_DIRECTORY.mkdir(parents=True)
    model_path = RUN_DIRECTORY / MODEL_FILENAME
    joblib.dump(model, model_path)
    metadata = {
        "model_version": BUNDLE_VERSION_V3,
        "data_origin": "simulated (generator-made); scenario labels only",
        "feature_order": list(FEATURE_NAMES),
        "parameters": parameters,
        "threshold": threshold,
        "training_source": "data/simulated_workflow_v3/splits/X_train.csv",
        "training_sha256_lf": _text_sha256(splits / "X_train.csv"),
        "model_sha256": sha256_file(model_path),
        "scikit_learn": sklearn.__version__,
        "reproduced_recorded_test_scores": True,
    }
    _write_json(RUN_DIRECTORY / METADATA_FILENAME, metadata)

    BUNDLE_DIRECTORY.mkdir(parents=True)

    def entry(path: Path) -> dict[str, str]:
        return {
            "path": os.path.relpath(path, BUNDLE_DIRECTORY).replace("\\", "/"),
            "sha256": sha256_file(path),
        }

    artifacts = {
        "model": entry(model_path),
        "metadata": entry(RUN_DIRECTORY / METADATA_FILENAME),
        "frozen_choice": entry(EVALUATION_DIRECTORY / "frozen_choice.json"),
        "test_results": entry(EVALUATION_DIRECTORY / "v3_candidate_results.json"),
        "test_predictions": entry(EVALUATION_DIRECTORY / "test_predictions.csv"),
    }
    _write_json(
        BUNDLE_DIRECTORY / "bundle_manifest.json",
        {
            "bundle_version": BUNDLE_VERSION_V3,
            "trusted_local_only": True,
            "feature_order": list(FEATURE_NAMES),
            "score_direction": SCORE_DIRECTION,
            "threshold": threshold,
            "strict_flag_rule": STRICT_FLAG_RULE,
            "artifacts": artifacts,
            "limitations": [
                "Trained and tested on simulated completed-case workflows only.",
                "Not a corruption detector, legal compliance engine, or validated Sri Lankan departmental model.",
                "Anomaly score is not a probability or confidence value.",
                "No individual-feature attribution is supplied by this bundle.",
            ],
        },
    )
    _write_json(
        BUNDLE_CONFIG_V3,
        {
            "bundle_version": BUNDLE_VERSION_V3,
            "bundle_manifest": "bundle_manifest.json",
            "trusted_local_artifact_paths": {name: item["path"] for name, item in artifacts.items()},
            "payload_model_paths_allowed": False,
        },
    )
    return BUNDLE_DIRECTORY


def _write_json(path: Path, value: dict[str, Any]) -> None:
    path.write_text(json.dumps(value, indent=2, sort_keys=True) + "\n", encoding="utf-8", newline="\n")


def load_v3_bundle(config_file: Path, config: dict[str, Any]) -> TrustedLocalBundle:
    """Verify every v3 artifact hash before the saved model is deserialized."""

    if config.get("payload_model_paths_allowed") is not False:
        raise ArtifactVerificationError("local inference configuration is not the trusted bundle version")
    manifest = _require_object(
        load_json(
            _resolve_trusted_path(
                config_file.parent, config.get("bundle_manifest"), description="bundle manifest"
            )
        ),
        description="bundle manifest",
    )
    if manifest.get("bundle_version") != BUNDLE_VERSION_V3 or manifest.get("trusted_local_only") is not True:
        raise ArtifactVerificationError("bundle manifest is not marked as trusted local versioned evidence")
    _require_exact_feature_order(manifest.get("feature_order"), description="bundle feature order")
    if manifest.get("score_direction") != SCORE_DIRECTION or manifest.get("strict_flag_rule") != STRICT_FLAG_RULE:
        raise ArtifactVerificationError("bundle does not preserve the score/threshold policy")

    artifacts = _require_object(manifest.get("artifacts"), description="bundle artifacts")
    configured = _require_object(
        config.get("trusted_local_artifact_paths"), description="configured artifact paths"
    )
    resolved: dict[str, Path] = {}
    for name in ("model", "metadata", "frozen_choice", "test_results", "test_predictions"):
        item = _require_object(artifacts.get(name), description=f"bundle artifact {name}")
        if configured.get(name) != item.get("path"):
            raise ArtifactVerificationError(f"configured path does not match manifest evidence for {name}")
        resolved[name] = _verify_hash_entry(item, base_directory=config_file.parent, description=name)

    metadata = _require_object(load_json(resolved["metadata"]), description="metadata")
    choice = _require_object(load_json(resolved["frozen_choice"]), description="frozen choice")
    _require_exact_feature_order(metadata.get("feature_order"), description="metadata feature order")
    threshold = float(manifest.get("threshold", float("nan")))
    if not math.isfinite(threshold) or threshold != metadata.get("threshold") or threshold != choice.get("threshold"):
        raise ArtifactVerificationError("bundle threshold differs from the recorded v3 choice")
    if metadata.get("model_sha256") != sha256_file(resolved["model"]):
        raise ArtifactVerificationError("model hash does not match metadata")

    # The hash was checked before this local, saved-model deserialization.
    model = joblib.load(resolved["model"])
    if not isinstance(model, IsolationForest):
        raise ArtifactVerificationError("saved model is not an IsolationForest")
    actual = model.get_params(deep=False)
    if any(actual.get(name) != value for name, value in metadata.get("parameters", {}).items()):
        raise ArtifactVerificationError("saved model parameters do not match metadata")
    if getattr(model, "n_features_in_", None) != len(FEATURE_NAMES):
        raise ArtifactVerificationError("saved model feature count does not match the contract")

    return TrustedLocalBundle(
        bundle_directory=config_file.parent,
        bundle_version=BUNDLE_VERSION_V3,
        manifest=manifest,
        frozen_run=VerifiedFrozenRun(
            dataset_directory=DATASET_DIRECTORY,
            run_directory=resolved["model"].parent,
            model_path=resolved["model"],
            model=model,
            metadata=metadata,
            threshold_record=choice,
            threshold=threshold,
        ),
    )


if __name__ == "__main__":
    print(build())
