#!/usr/bin/env python3
"""Simulated completed-workflow dataset v3 for the C4 workflow-anomaly research line.

WHAT THIS IS
  A SIMULATED (generator-made) population of completed state-land lease workflow
  traces. It is NOT actual departmental data and carries no real person, parcel or
  officer. Every file it writes records that origin. Labels are generator scenario
  labels, not findings of misconduct or legal non-compliance.

WHY IT EXISTS
  The v1 population was supplied without a generator, so no new unspent test split
  could be produced from it. This generator is seeded and recorded, so the dataset is
  reproducible and the test split can be sealed.

DURATION RULES (study-owner supplied; official source reference still to be cited)
  * whole-case elapsed time over 60 days (two months)  -> anomalous (extended_duration)
  * whole-case elapsed time under 14 days (two weeks)  -> anomalous (rushed_duration)
  * every other case type keeps elapsed time inside the normal band, so the duration
    rules do not decide those labels. Reference-normal cases are generated with a 0.5 day
    margin inside each limit (14.5 to 59.5 days) so the labels are never ambiguous.

STRUCTURAL ANOMALY TYPES: excessive_handoffs, repeated_correction_loop,
  duplicated_sequence, increased_event_count. Benign look-alikes (one re-submission, an
  extra clearance, slow-but-legal and fast-but-legal cases) are generated as NORMAL so
  the task is not trivially separable.

SPLITS: 800 train (reference-normal only) / 400+144 validation / 400+144 test.
  The test split is sealed: choices are made on validation and test is scored once.

Run (standard library + numpy; writes beside this script, existing outputs rejected):
    python generate_simulated_v3.py
"""

from __future__ import annotations

import csv
import hashlib
import json
import re
import sys
from datetime import datetime, timedelta
from pathlib import Path

import numpy as np

SEED = 20261224
N_NORMAL = 1600
N_PER_TYPE = 48
TYPES = ["extended_duration", "rushed_duration", "excessive_handoffs",
         "repeated_correction_loop", "duplicated_sequence", "increased_event_count"]
UPPER_DAYS, LOWER_DAYS = 60.0, 14.0
NORMAL_MIN, NORMAL_MAX = 14.5, 59.5
EXTENDED_MIN, RUSHED_MAX = 60.5, 13.5
ORIGIN = "simulated_by_generate_simulated_v3"
LABEL_SCOPE = "generator_scenario_label_only"
SUFFIX = re.compile(r"\s*\((?:Repeated|Re-submission|Correction Requested)\)\s*$")
FEATURES = ["event_count", "elapsed_days", "max_gap_hours", "mean_gap_hours", "unique_activities",
            "repeated_activity_count", "resource_handoffs", "institution_switches", "distinct_resources"]

POOL = {"DS": 20, "Survey": 12, "Environmental": 12, "Irrigation": 12, "Agrarian": 12,
        "PLC_DLC": 6, "LCGD": 4, "Registry": 4, "Ministry": 4,
        "Legal Affairs Division": 1, "External Audit Unit": 1, "District Secretariat Liaison": 1}

HEAD = [("DS Application Received", "DS"), ("DS Initial Review", "DS"),
        ("Survey Clearance Requested", "Survey"), ("Survey Clearance Issued", "Survey")]
ENV = [("Environmental Clearance Requested", "Environmental"), ("Environmental Clearance Issued", "Environmental")]
IRR = [("Irrigation Dept Clearance Requested", "Irrigation"), ("Irrigation Dept Clearance Issued", "Irrigation")]
AGR = [("Agrarian Services Clearance Requested", "Agrarian"), ("Agrarian Services Clearance Issued", "Agrarian")]
FIELD = [("DS Field Report Requested", "DS"), ("DS Field Report Issued", "DS")]
PLC = [("PLC/DLC Review", "PLC_DLC"), ("PLC/DLC Recommendation", "PLC_DLC")]
LCGD_A = [("LCGD Case Intake", "LCGD"), ("LCGD Review", "LCGD")]
HIGHER = [("Higher Approval Requested", "Ministry"), ("Higher Approval Granted", "Ministry")]
DECISION = [("LCGD Lease Decision", "LCGD")]
REG = [("Registration Requested", "Registry"), ("Registration Completed", "Registry")]
FINAL = [("DS Final Notification", "DS")]
FINAL_ACTIVITY = "DS Final Notification"
ROUTES = ["Residential", "Institutional", "Commercial", "Agricultural"]
REG_P = {"Residential": 0.7, "Institutional": 0.8, "Commercial": 0.8, "Agricultural": 0.4}

EXTRA_EVENTS = [("Additional Document Requested", "DS"), ("Additional Document Received", "DS"),
                ("Legal Opinion Requested", "DS"), ("Legal Opinion Provided", "Legal Affairs Division"),
                ("Boundary Verification Requested", "DS"), ("Boundary Verification Completed", "Survey"),
                ("Public Notice Published", "District Secretariat Liaison"),
                ("Objection Window Closed", "District Secretariat Liaison"),
                ("Valuation Requested", "DS"), ("Valuation Report Issued", "Survey"),
                ("Internal Audit Query", "External Audit Unit"), ("Internal Audit Response", "DS")]


def gap_median_hours(activity: str) -> float:
    if activity.endswith(("Issued", "Granted", "Completed", "Recommendation")):
        return 70.0
    if activity.endswith("Requested"):
        return 20.0
    if "Review" in activity:
        return 40.0
    return 30.0


def make_event(activity: str, inst: str, mu: float | None = None) -> dict:
    return {"a": activity, "i": inst, "mu": gap_median_hours(activity) if mu is None else mu, "force": False}


def base_events(route: str, rng: np.random.Generator) -> list[dict]:
    steps = list(HEAD)
    if route == "Institutional":
        steps += ENV + IRR
    elif route == "Commercial":
        steps += ENV
    elif route == "Agricultural":
        steps += AGR
    if route != "Agricultural":
        steps += FIELD
    steps += PLC + LCGD_A
    if route in ("Institutional", "Commercial") and rng.random() < 0.5:
        steps += HIGHER
    elif route == "Residential" and rng.random() < 0.05:
        steps += HIGHER
    steps += DECISION
    if rng.random() < REG_P[route]:
        steps += REG
    steps += FINAL
    return [make_event(a, i) for a, i in steps]


def add_benign(events: list[dict], route: str, rng: np.random.Generator) -> tuple[list[dict], list[str]]:
    notes: list[str] = []
    if rng.random() < 0.12:
        cands = [k for k, e in enumerate(events[1:-1], start=1) if "Review" in e["a"] or e["a"].endswith("Issued")]
        if cands:
            k = int(rng.choice(cands))
            events = events[:k + 1] + [make_event(events[k]["a"] + " (Re-submission)", events[k]["i"], 24.0)] + events[k + 1:]
            notes.append("single_resubmission")
    if rng.random() < 0.08 and route in ("Residential", "Commercial", "Agricultural"):
        have = {e["a"] for e in events}
        extra = IRR if route != "Agricultural" else ENV
        if extra[0][0] not in have:
            events = events[:4] + [make_event(a, i) for a, i in extra] + events[4:]
            notes.append("extra_clearance")
    return events, notes


def band(value: float, lo: float, hi: float, reverse: bool = False) -> str:
    frac = (value - lo) / (hi - lo)
    frac = 1 - frac if reverse else frac
    return "mild" if frac < 0.34 else "moderate" if frac < 0.67 else "severe"


def inject(kind: str, events: list[dict], rng: np.random.Generator) -> tuple[list[dict], str, dict]:
    n = len(events)
    if kind == "duplicated_sequence":
        size = int(rng.integers(2, 7))
        start = int(rng.integers(2, n - size - 1))
        block = [e for e in events[start:start + size]]
        dup = [make_event(e["a"].split(" (")[0] + " (Repeated)", e["i"], 20.0) for e in block]
        out = events[:start + size] + dup + events[start + size:]
        return out, band(size, 2, 6), {"block_size": size}
    if kind == "repeated_correction_loop":
        loops = int(rng.integers(2, 5))
        cands = [k for k, e in enumerate(events[1:-1], start=1) if "Review" in e["a"] or e["a"].endswith("Issued")]
        k = int(rng.choice(cands))
        base = events[k]["a"].split(" (")[0]
        ins: list[dict] = []
        for _ in range(loops):
            ins.append(make_event(base + " (Correction Requested)", "DS", 22.0))
            ins.append(make_event(base + " (Re-submission)", events[k]["i"], 36.0))
        return events[:k + 1] + ins + events[k + 1:], band(loops, 2, 4), {"loops": loops}
    if kind == "excessive_handoffs":
        pairs = int(rng.integers(2, 6))
        partner = events[int(rng.integers(2, n - 3))]["i"]
        partner = "Survey" if partner == "DS" else partner
        ins = []
        for _ in range(pairs):
            e1 = make_event("Returned for Clarification", partner, 18.0); e1["force"] = True
            e2 = make_event("Clarification Provided", "DS", 18.0); e2["force"] = True
            ins += [e1, e2]
        k = int(rng.integers(3, n - 3))
        return events[:k] + ins + events[k:], band(pairs, 2, 5), {"pairs": pairs}
    if kind == "increased_event_count":
        m = int(rng.integers(6, 13))
        chosen = rng.choice(len(EXTRA_EVENTS), size=m, replace=False)
        out = list(events)
        for c in sorted(chosen):
            a, i = EXTRA_EVENTS[int(c)]
            out.insert(int(rng.integers(2, len(out) - 1)), make_event(a, i, 18.0))
        return out, band(m, 6, 12), {"extra_events": m}
    return events, "n/a", {}


def timestamps(events: list[dict], start: datetime, target_days: float, rng: np.random.Generator,
               stall: bool) -> list[datetime]:
    n = len(events)
    mu = np.array([e["mu"] for e in events[1:]], dtype=float)
    w = rng.lognormal(np.log(mu), 0.6)
    if stall:
        w[int(rng.integers(0, n - 1))] *= float(rng.uniform(8, 25))
    total = target_days * 24.0
    floor = 1.0
    gaps = floor + max(total - floor * (n - 1), 0.0) * w / w.sum()
    out, prev = [start], start
    for g in gaps:
        t = prev + timedelta(hours=float(g))
        out.append(t)
        prev = t
    snapped: list[datetime] = []
    last: datetime | None = None
    for t in out:
        if rng.random() < 0.85:
            while t.weekday() >= 5:
                t += timedelta(days=1)
            t = t.replace(hour=min(max(t.hour, 8), 16), minute=int(rng.integers(0, 60)), second=int(rng.integers(0, 60)))
        if last is not None and t <= last:
            t = last + timedelta(minutes=int(rng.integers(20, 180)))
        snapped.append(t.replace(microsecond=0))
        last = snapped[-1]
    return snapped


def assign_resources(events: list[dict], rng: np.random.Generator) -> list[tuple[str, str]]:
    out: list[tuple[str, str]] = []
    weights: dict[str, np.ndarray] = {}
    for e in events:
        inst = e["i"]
        size = POOL[inst]
        if inst not in weights:
            w = 1.0 / (np.arange(size) + 1.0) ** 0.8
            weights[inst] = rng.permutation(w / w.sum())
        prev = out[-1] if out else None
        pick = None
        if prev and prev[0] == inst and not e["force"] and rng.random() < 0.45:
            pick = prev[1]
        if pick is None:
            for _ in range(8):
                cand = f"{inst.replace(' ', '_')}_Officer_{int(rng.choice(size, p=weights[inst])) + 1}"
                if not (prev and e["force"] and cand == prev[1] and prev[0] == inst):
                    pick = cand
                    break
            pick = pick or cand
        out.append((inst, pick))
    return out


def canonical(activity: str) -> str:
    return SUFFIX.sub("", activity)


def case_features(rows: list[dict]) -> dict:
    ts = [r["_t"] for r in rows]
    gaps = [(b - a).total_seconds() / 3600.0 for a, b in zip(ts, ts[1:])]
    acts = [canonical(r["activity"]) for r in rows]
    res = [(r["institution"], r["resource"]) for r in rows]
    n = len(rows)
    return {"event_count": n,
            "elapsed_days": (ts[-1] - ts[0]).total_seconds() / 86400.0,
            "max_gap_hours": max(gaps), "mean_gap_hours": sum(gaps) / len(gaps),
            "unique_activities": len(set(acts)), "repeated_activity_count": n - len(set(acts)),
            "resource_handoffs": sum(a != b for a, b in zip(res, res[1:])),
            "institution_switches": sum(a[0] != b[0] for a, b in zip(res, res[1:])),
            "distinct_resources": len(set(res))}


def normal_target(rng: np.random.Generator) -> tuple[float, str | None]:
    u = rng.random()
    if u < 0.08:
        return float(rng.uniform(14.8, 20.0)), "fast_but_legal"
    if u < 0.18:
        return float(rng.uniform(50.0, 59.0)), "slow_but_legal"
    return float(np.clip(rng.lognormal(np.log(32.0), 0.28), 20.0, 49.0)), None


def build_case(kind: str, rng: np.random.Generator) -> dict:
    route = ROUTES[int(rng.integers(0, 4))]
    for _attempt in range(200):
        events = base_events(route, rng)
        notes: list[str] = []
        severity = "n/a"
        stall = False
        if kind == "normal":
            events, notes = add_benign(events, route, rng)
            target, extra_note = normal_target(rng)
            if extra_note:
                notes.append(extra_note)
        elif kind == "extended_duration":
            u = rng.random()
            target = float(rng.uniform(61, 75) if u < 0.3 else rng.uniform(75, 120) if u < 0.8 else rng.uniform(120, 260))
            severity = band(target, 60, 260) if u >= 0.3 else "mild"
            stall = bool(rng.random() < 0.5)
        elif kind == "rushed_duration":
            u = rng.random()
            target = float(rng.uniform(10, 13.4) if u < 0.3 else rng.uniform(6, 10) if u < 0.7 else rng.uniform(3, 6))
            severity = band(target, 3, 13.4, reverse=True) if u >= 0.3 else "mild"
        else:
            events, severity, _ = inject(kind, events, rng)
            target = float(np.clip(rng.lognormal(np.log(32.0), 0.25), 20.0, 49.0))
        start = datetime(2023, 1, 2) + timedelta(days=int(rng.integers(0, 910)))
        while start.weekday() >= 5:
            start += timedelta(days=1)
        start = start.replace(hour=int(rng.integers(8, 16)), minute=int(rng.integers(0, 60)), second=int(rng.integers(0, 60)))
        ts = timestamps(events, start, target, rng, stall)
        elapsed = (ts[-1] - ts[0]).total_seconds() / 86400.0
        ok = (EXTENDED_MIN <= elapsed if kind == "extended_duration"
              else elapsed <= RUSHED_MAX if kind == "rushed_duration"
              else NORMAL_MIN <= elapsed <= NORMAL_MAX)
        if ok:
            break
    else:
        raise RuntimeError(f"could not satisfy duration constraint for {kind}")
    res = assign_resources(events, rng)
    rows = [{"event_seq": k + 1, "activity": e["a"], "institution": e["i"], "resource": r[1],
             "timestamp": ts[k].isoformat(), "activity_canonical": canonical(e["a"]), "_t": ts[k]}
            for k, (e, r) in enumerate(zip(events, res))]
    assert rows[-1]["activity"] == FINAL_ACTIVITY, "final notification must be last"
    return {"route": route, "kind": kind, "severity": severity, "benign": ";".join(notes) or "none",
            "rows": rows, "features": case_features(rows)}


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    h.update(path.read_bytes())
    return h.hexdigest()


def main() -> int:
    base = Path(__file__).resolve().parent
    out_prepared, out_splits = base / "prepared", base / "splits"
    if out_prepared.exists() or out_splits.exists():
        print("Refusing to overwrite existing prepared/ or splits/ output.", file=sys.stderr)
        return 2
    rng = np.random.default_rng(SEED)
    plan = ["normal"] * N_NORMAL + [t for t in TYPES for _ in range(N_PER_TYPE)]
    plan = [plan[i] for i in rng.permutation(len(plan))]
    cases = []
    for idx, kind in enumerate(plan, start=1):
        c = build_case(kind, rng)
        c["case_id"] = f"CASE-V3-{idx:05d}"
        cases.append(c)

    split_of: dict[str, str] = {}
    normal_ids = [c["case_id"] for c in cases if c["kind"] == "normal"]
    for k, cid in enumerate(normal_ids):
        split_of[cid] = "train" if k < 800 else "validation" if k < 1200 else "test"
    for t in TYPES:
        ids = [c["case_id"] for c in cases if c["kind"] == t]
        for k, cid in enumerate(ids):
            split_of[cid] = "validation" if k < 24 else "test"

    out_prepared.mkdir(parents=True)
    out_splits.mkdir(parents=True)
    with open(out_prepared / "event_log.csv", "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["case_id", "event_seq", "activity", "institution", "resource", "timestamp",
                    "activity_canonical", "record_origin"])
        for c in cases:
            for r in c["rows"]:
                w.writerow([c["case_id"], r["event_seq"], r["activity"], r["institution"], r["resource"],
                            r["timestamp"], r["activity_canonical"], ORIGIN])
    with open(out_prepared / "case_catalog.csv", "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["case_id", "label", "perturbation_type", "severity_band", "legal_route",
                    "benign_variation", "record_origin", "label_scope", "generator_seed"])
        for c in cases:
            w.writerow([c["case_id"], "reference-normal" if c["kind"] == "normal" else "controlled-perturbation",
                        "none" if c["kind"] == "normal" else c["kind"], c["severity"], c["route"],
                        c["benign"], ORIGIN, LABEL_SCOPE, SEED])
    with open(out_prepared / "case_features.csv", "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["case_id"] + FEATURES)
        for c in cases:
            w.writerow([c["case_id"]] + [repr(c["features"][k]) if isinstance(c["features"][k], float)
                                         else c["features"][k] for k in FEATURES])
    with open(out_splits / "split_manifest.csv", "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["case_id", "split"])
        for c in cases:
            w.writerow([c["case_id"], split_of[c["case_id"]]])
    for split in ("train", "validation", "test"):
        part = [c for c in cases if split_of[c["case_id"]] == split]
        with open(out_splits / f"X_{split}.csv", "w", newline="", encoding="utf-8") as f:
            w = csv.writer(f)
            w.writerow(FEATURES)
            for c in part:
                w.writerow([repr(c["features"][k]) if isinstance(c["features"][k], float) else c["features"][k]
                            for k in FEATURES])
        with open(out_splits / f"keys_{split}.csv", "w", newline="", encoding="utf-8") as f:
            w = csv.writer(f)
            w.writerow(["case_id"])
            for c in part:
                w.writerow([c["case_id"]])
        if split != "train":
            with open(out_splits / f"y_{split}.csv", "w", newline="", encoding="utf-8") as f:
                w = csv.writer(f)
                w.writerow(["case_id", "simulated_anomaly_label", "perturbation_type", "severity_band"])
                for c in part:
                    w.writerow([c["case_id"], 0 if c["kind"] == "normal" else 1,
                                "none" if c["kind"] == "normal" else c["kind"], c["severity"]])

    counts = {s: sum(1 for v in split_of.values() if v == s) for s in ("train", "validation", "test")}
    manifest = {
        "dataset": "simulated_workflow_v3", "record_origin": ORIGIN, "label_scope": LABEL_SCOPE,
        "generator_seed": SEED, "n_cases": len(cases), "split_counts": counts,
        "normal_cases": N_NORMAL, "anomalies_per_type": N_PER_TYPE, "types": TYPES,
        "duration_rules_days": {"over_is_anomalous": UPPER_DAYS, "under_is_anomalous": LOWER_DAYS,
                                "reference_normal_generated_between": [NORMAL_MIN, NORMAL_MAX],
                                "source": "study owner; official source reference still to be cited"},
        "disclosure": ("Simulated population produced by a seeded generator. Not actual departmental data. "
                       "Labels are scenario labels and do not indicate misconduct or legal non-compliance. "
                       "Real-world accuracy is not established by results on this dataset."),
        "test_split_sealed": True,
    }
    (base / "manifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    sums = {str(p.relative_to(base)).replace("\\", "/"): sha256(p)
            for p in sorted(base.rglob("*.csv"))}
    sums["generate_simulated_v3.py"] = sha256(Path(__file__))
    (base / "checksums.json").write_text(json.dumps(sums, indent=2), encoding="utf-8")
    print(json.dumps({"cases": len(cases), "splits": counts}))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
