import json
import shutil

import pytest

from anomaly_detection import v3_bundle
from anomaly_detection.bundle import (
    ANOMALY_ROOT,
    DEFAULT_BUNDLE_CONFIG,
    DEFAULT_BUNDLE_DIRECTORY,
    ArtifactVerificationError,
    load_trusted_local_bundle,
)


def test_default_bundle_is_v3_with_the_recorded_threshold() -> None:
    bundle = load_trusted_local_bundle(DEFAULT_BUNDLE_CONFIG)

    assert bundle.bundle_version == "workflow_anomaly_model_v3"
    assert bundle.frozen_run.threshold == 0.564001


def test_v1_bundle_still_loads_for_rollback() -> None:
    bundle = load_trusted_local_bundle(DEFAULT_BUNDLE_DIRECTORY / "local_inference_config.json")

    assert bundle.bundle_version == "workflow_anomaly_model_v1"
    assert bundle.frozen_run.threshold == 0.5743688923115832


def test_v3_bundle_with_a_changed_threshold_is_rejected() -> None:
    copy = ANOMALY_ROOT / "bundles" / "tmp_tampered_v3"
    shutil.copytree(v3_bundle.BUNDLE_DIRECTORY, copy)
    try:
        manifest_path = copy / "bundle_manifest.json"
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        manifest["threshold"] = 0.9
        manifest_path.write_text(json.dumps(manifest), encoding="utf-8")

        with pytest.raises(ArtifactVerificationError, match="threshold"):
            load_trusted_local_bundle(copy / "local_inference_config.json")
    finally:
        shutil.rmtree(copy)


def test_service_features_match_the_v3_training_data() -> None:
    v3_bundle._check_feature_parity()
