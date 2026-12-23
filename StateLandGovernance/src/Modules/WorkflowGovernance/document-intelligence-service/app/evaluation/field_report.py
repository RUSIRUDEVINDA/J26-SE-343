"""Per-field extraction report for one analysed document, for a human to run and read.

OFFLINE ONLY. It reads two files and never calls OCR, Gemini or any service:
  * a ground-truth file the operator filled in by hand (see build_truth_template), and
  * a saved response of the service's /analyze endpoint (AnalyzeResponse JSON).
It is not imported by the API or by the existing evaluation runner, so nothing runs it automatically.

Per field, exactly one result:
  exact_match   a value was proposed, its quote was found in the OCR text, and it equals the correct value or any
                "accepted_values" entry (conservative normalisation only: case, spaces, punctuation spacing, Unicode form,
                and the invisible joiners U+200C / U+200D, which are ignored on both sides)
  language_mismatch  a grounded value in Latin script where Sinhala was expected, or the reverse. The meaning may be right
                (for example "Puttalam" for පුත්තලම); it is reported separately so it is not mistaken for a wrong fact
  wrong_value   a value was proposed with a grounded quote, but it differs from the correct value
  ungrounded    a value was proposed but its quote was NOT found in the OCR text (the note says whether the value was right)
  missing       the document has the field, but no value was proposed
Fields the operator marked as not in the document are reported separately and never count as missing.
"""

import argparse
import json
import re
import sys
import unicodedata
from pathlib import Path
from typing import Any, Dict, List, Optional

from app.evaluation.semantic_metrics import normalize_field_value
from app.semantic.catalog import CANONICAL_FIELDS
from app.semantic.grounding import find_quote_offsets

RESULTS = ("exact_match", "language_mismatch", "wrong_value", "ungrounded", "missing")

_JOINERS = re.compile("[\u200c\u200d]")

# Type hints only. They say what kind of value to write, never what the value is.
VALUE_TYPE_HINTS: Dict[str, str] = {
    "applicant_name": "text: full name of the person or company, as written",
    "applicant_type": "text: Individual / Company / other, as written",
    "project_title": "text: the project title, as written",
    "project_purpose": "text: the stated purpose, as written",
    "land_location": "text: village, town or address, as written",
    "district": "text: district name, as written",
    "divisional_secretariat_division": "text: DS division name, as written",
    "land_extent": "number or A-R-P text, exactly as written",
    "land_extent_unit": "text: the unit word as written (acres, hectares, perches, roods)",
    "requested_lease_period": "text: the period as written (for example the number of years)",
    "proposed_land_use": "text: the land use as written",
    "investment_amount": "number as written, including separators if present",
    "investment_currency": "text: currency as written (LKR, Rs., USD ...)",
    "expected_employment": "number or text as written",
    "project_description": "text: copy the one sentence the system should find",
    "supporting_document_references": "text: the documents mentioned, as written",
    "legal_statutory_basis": "text: the law or section cited, as written",
}


def build_truth_template(document_name: str = "Proposal1.pdf") -> Dict[str, Any]:
    """The empty ground-truth file for the 17 canonical fields. Nothing is pre-filled."""
    return {
        "document": document_name,
        "instructions": [
            "Fill this from the PDF yourself. Do not copy anything from the system's own output.",
            "present_in_document: true if the PDF states this field, false if it does not, leave null if unsure (it is then left out of the score).",
            "correct_value: the value exactly as the PDF writes it. page: 1-based page number. quote: the exact words on that page.",
            "accepted_values (optional): other spellings that should also count as exact, for example the same value in English or a spelling variant.",
            "Matching is conservative: case, repeated spaces, spacing around , ; : / ( ) - and the invisible joiners U+200C / U+200D are ignored. Nothing else is.",
        ],
        "fields": [
            {
                "code": code,
                "display_name": field.display_name,
                "description": field.description,
                "expected_value_type": VALUE_TYPE_HINTS.get(code, "text"),
                "present_in_document": None,
                "correct_value": "",
                "accepted_values": [],
                "page": None,
                "quote": "",
            }
            for code, field in CANONICAL_FIELDS.items()
        ],
    }


def _read_engine_psm() -> str:
    """The page segmentation mode the OCR engine really passes (read from its source, so the report cannot drift)."""
    try:
        source = (Path(__file__).resolve().parent.parent / "ocr" / "engine.py").read_text(encoding="utf-8")
        found = sorted(set(re.findall(r"--psm\s+(\d+)", source)))
        return ",".join(found) if found else "not set"
    except OSError:
        return "unknown"


def service_settings() -> Dict[str, Any]:
    """Non-secret service settings that affect OCR and grounding. The API key is never read here."""
    try:
        from app.core.config import settings
        return {
            "ocr_pdf_dpi": settings.ocr_pdf_dpi,
            "ocr_default_language": settings.ocr_default_language,
            "tesseract_psm": _read_engine_psm(),
            "tesseract_oem": "not set (Tesseract default)",
            "preprocessing": "CLAHE contrast, 3x3 median blur, global Otsu threshold, deskew",
            "grounding_approximate_enabled": settings.grounding_approximate_enabled,
            "grounding_approximate_min_similarity": settings.grounding_approximate_min_similarity,
        }
    except Exception as exc:  # the report must still work if settings cannot load
        return {"error": f"service settings unavailable: {type(exc).__name__}"}


def _is_blank(value: Any) -> bool:
    return value is None or not str(value).strip()


def comparable(value: Any) -> str:
    """The form two values are compared in: conservative normalisation, with the invisible joiners U+200C and U+200D ignored."""
    return normalize_field_value(_JOINERS.sub("", "" if value is None else str(value)))


def script_of(value: Any) -> str:
    """'sinhala' or 'latin' when the value's letters are all of one script; 'mixed' or 'none' otherwise (digits and symbols are ignored)."""
    sinhala = latin = 0
    for ch in "" if value is None else str(value):
        if not unicodedata.category(ch).startswith("L"):
            if unicodedata.category(ch).startswith("M") and "\u0d80" <= ch <= "\u0dff":
                sinhala += 1
            continue
        if "\u0d80" <= ch <= "\u0dff":
            sinhala += 1
        elif ch.isascii():
            latin += 1
    if sinhala and not latin:
        return "sinhala"
    if latin and not sinhala:
        return "latin"
    return "mixed" if sinhala and latin else "none"


def accepted_forms(entry: Dict[str, Any]) -> List[str]:
    """The correct value plus any accepted_values, as comparable strings. An old-format entry has only correct_value."""
    values = [entry.get("correct_value")] + list(entry.get("accepted_values") or [])
    return [comparable(v) for v in values if not _is_blank(v)]


def is_language_mismatch(proposed: Any, entry: Dict[str, Any]) -> bool:
    """True when the proposed value is in one script and every expected value is in the other (Latin vs Sinhala)."""
    proposed_script = script_of(proposed)
    expected_scripts = {script_of(v) for v in [entry.get("correct_value")] + list(entry.get("accepted_values") or []) if not _is_blank(v)}
    return proposed_script in ("latin", "sinhala") and expected_scripts == ({"sinhala"} if proposed_script == "latin" else {"latin"})


def _chosen_candidate(analysis: Dict[str, Any], code: str) -> Optional[Dict[str, Any]]:
    """The candidate the service would offer for a field: the preferred one, else the best-ranked one with a value."""
    candidates = [c for c in analysis.get("all_candidates") or analysis.get("facts") or [] if c.get("field_code") == code]
    with_value = [c for c in candidates if not _is_blank(c.get("canonical_value"))]
    if not with_value:
        return None
    preferred = [c for c in with_value if c.get("is_preferred")]
    return (preferred or sorted(with_value, key=lambda c: c.get("rank", 1)))[0]


def _page_texts(analysis: Dict[str, Any]) -> Dict[int, str]:
    return {p["page_number"]: (p.get("clean_text") or p.get("text") or p.get("raw_text") or "") for p in analysis.get("pages", [])}


def _judge(entry: Dict[str, Any], candidate: Optional[Dict[str, Any]], proposed: Any, correct: Any) -> tuple:
    """One scoring rule for one proposed value (the canonical value or the raw value): returns (result, note)."""
    value_matches = candidate is not None and comparable(proposed) in accepted_forms(entry)
    if candidate is None:
        return "missing", ""
    if not candidate.get("is_evidence_verified"):
        note = "value is right, but the quote was not found in the OCR text" if value_matches else "value differs and the quote was not found in the OCR text"
        if "APPROXIMATE" in (candidate.get("validation_warning") or ""):
            note += " (approximate location offered)"
        return "ungrounded", note
    if value_matches:
        return "exact_match", ("matched an accepted value" if comparable(proposed) != comparable(entry.get("correct_value")) else "")
    if is_language_mismatch(proposed, entry):
        return "language_mismatch", f"proposed in {script_of(proposed)} script, expected in {script_of(correct)}; the meaning may be right, compare by eye"
    return "wrong_value", ""


def _raw_value_of(candidate: Optional[Dict[str, Any]]) -> Any:
    """What the model copied from the document (raw_value); the canonical value when the service gave no raw value."""
    if candidate is None:
        return None
    raw = candidate.get("raw_value")
    return raw if not _is_blank(raw) else candidate.get("canonical_value")


def build_field_report(truth: Dict[str, Any], analysis: Dict[str, Any], label: str = "", settings_info: Optional[Dict[str, Any]] = None) -> Dict[str, Any]:
    inventory = {i.get("field_code"): i for i in analysis.get("field_inventory", [])}
    pages = _page_texts(analysis)
    rows: List[Dict[str, Any]] = []
    counts = {name: 0 for name in RESULTS}
    raw_counts = {name: 0 for name in RESULTS}
    not_in_document = unlabelled = unexpected = 0
    for entry in truth.get("fields", []):
        code = entry["code"]
        present = entry.get("present_in_document")
        correct = entry.get("correct_value") or next((v for v in entry.get("accepted_values") or [] if not _is_blank(v)), None)
        candidate = _chosen_candidate(analysis, code)
        item = inventory.get(code, {})
        proposed = None if candidate is None else candidate.get("canonical_value")
        row: Dict[str, Any] = {
            "field": code, "truth": correct or "", "predicted": proposed or "",
            "truth_page": entry.get("page"), "predicted_page": None if candidate is None else (candidate.get("evidence") or {}).get("page_number"),
            "service_status": item.get("status", "Missing"), "result": None, "note": "",
            "raw_predicted": "" if candidate is None else (_raw_value_of(candidate) or ""), "raw_result": None, "raw_note": "",
        }
        if present is False:
            row["result"] = row["raw_result"] = "not_in_document"
            not_in_document += 1
            if proposed:
                unexpected += 1
                row["note"] = "a value was proposed for a field the PDF does not state"
            rows.append(row)
            continue
        if present is None and _is_blank(correct):
            row["result"] = row["raw_result"] = "unlabelled"
            unlabelled += 1
            rows.append(row)
            continue
        if _is_blank(correct):
            row["result"] = row["raw_result"] = "unlabelled"
            row["note"] = "marked present but no correct value written"
            unlabelled += 1
            rows.append(row)
            continue
        result, row["note"] = _judge(entry, candidate, proposed, correct)
        raw_result, row["raw_note"] = _judge(entry, candidate, row["raw_predicted"], correct)
        quote = (candidate or {}).get("evidence") or {}
        if candidate is not None and quote.get("page_number") in pages and quote.get("quote"):
            _, _, in_ocr = find_quote_offsets(pages[quote["page_number"]], quote["quote"])
            row["quote_found_in_ocr"] = in_ocr
        row["result"] = result
        row["raw_result"] = raw_result
        counts[result] += 1
        raw_counts[raw_result] += 1
        rows.append(row)
    evaluated = sum(counts.values())
    return {
        "label": label,
        "run": {
            "ocr_language_mode": analysis.get("language_mode"), "preprocessed": analysis.get("preprocessed"),
            "page_count": analysis.get("page_count"), "semantic_provider": analysis.get("semantic_provider"),
            "model": analysis.get("model_identifier"), "prompt_version": analysis.get("prompt_version"),
            "durations_ms": analysis.get("duration_breakdown"),
        },
        "service_settings": settings_info if settings_info is not None else service_settings(),
        "counts": {**counts, "evaluated": evaluated, "not_in_document": not_in_document, "unlabelled": unlabelled, "unexpected_prediction": unexpected},
        "exact_match_rate": None if evaluated == 0 else round(counts["exact_match"] / evaluated, 4),
        "usable": counts["exact_match"] + counts["language_mismatch"],
        "raw_counts": {**raw_counts, "evaluated": evaluated},
        "raw_exact_match_rate": None if evaluated == 0 else round(raw_counts["exact_match"] / evaluated, 4),
        "raw_usable": raw_counts["exact_match"] + raw_counts["language_mismatch"],
        "rows": rows,
    }


def _cell(value: Any, limit: int = 38) -> str:
    text = "" if value is None else str(value).replace("|", "/").replace("\n", " ").strip()
    return text if len(text) <= limit else text[: limit - 1] + "…"


def render_table(report: Dict[str, Any]) -> str:
    lines = [f"### Field report{': ' + report['label'] if report.get('label') else ''}", ""]
    run, svc, c = report["run"], report["service_settings"], report["counts"]
    lines += [
        f"OCR language mode: {run['ocr_language_mode']} | preprocessed: {run['preprocessed']} | pages: {run['page_count']} | "
        f"DPI: {svc.get('ocr_pdf_dpi')} | psm: {svc.get('tesseract_psm')} | oem: {svc.get('tesseract_oem')}",
        f"Model: {run['model']} ({run['semantic_provider']}) | prompt: {run['prompt_version']} | approximate grounding: {svc.get('grounding_approximate_enabled')}",
        "",
        "| Field | Correct value | Proposed value | Page (truth/found) | Result | Raw value | Raw result | Service status | Note |",
        "|---|---|---|---|---|---|---|---|---|",
    ]
    for r in report["rows"]:
        lines.append(f"| {r['field']} | {_cell(r['truth'])} | {_cell(r['predicted'])} | {r['truth_page'] or '-'}/{r['predicted_page'] or '-'} | "
                     f"{r['result']} | {_cell(r.get('raw_predicted'))} | {r.get('raw_result') or r['result']} | {r['service_status']} | {_cell(r['note'], 60)} |")
    rate = "n/a" if report["exact_match_rate"] is None else f"{report['exact_match_rate']:.0%}"
    lines += ["", f"Exact match {c['exact_match']} | language mismatch {c.get('language_mismatch', 0)} | wrong value {c['wrong_value']} | "
              f"ungrounded {c['ungrounded']} | missing {c['missing']} | evaluated {c['evaluated']} | exact-match rate {rate}",
              f"Usable (exact + language mismatch) {report.get('usable', c['exact_match'] + c.get('language_mismatch', 0))}",
              "Raw value scoring (what the model copied): "
              + " | ".join(f"{label} {report.get('raw_counts', c).get(key, 0)}" for label, key in (("exact match", "exact_match"), ("language mismatch", "language_mismatch"), ("wrong value", "wrong_value"), ("ungrounded", "ungrounded"), ("missing", "missing")))
              + f" | usable {report.get('raw_usable', report.get('usable', 0))}",
              f"Not in document {c['not_in_document']} | unlabelled (left out) {c['unlabelled']} | proposed for absent field {c['unexpected_prediction']}"]
    return "\n".join(lines)


def compare_reports(a: Dict[str, Any], b: Dict[str, Any]) -> str:
    rank = {"exact_match": 4, "language_mismatch": 3, "wrong_value": 2, "ungrounded": 1, "missing": 0}
    by_a = {r["field"]: r["result"] for r in a["rows"]}
    lines = [f"### Compare: {a.get('label') or 'A'} -> {b.get('label') or 'B'}", "",
             f"OCR language: {a['run']['ocr_language_mode']} -> {b['run']['ocr_language_mode']} | DPI: {a['service_settings'].get('ocr_pdf_dpi')} -> {b['service_settings'].get('ocr_pdf_dpi')} "
             f"| psm: {a['service_settings'].get('tesseract_psm')} -> {b['service_settings'].get('tesseract_psm')} | approximate grounding: "
             f"{a['service_settings'].get('grounding_approximate_enabled')} -> {b['service_settings'].get('grounding_approximate_enabled')}",
             "", "| Field | A | B | Change |", "|---|---|---|---|"]
    changed = 0
    for row in b["rows"]:
        before, after = by_a.get(row["field"]), row["result"]
        if before == after:
            continue
        changed += 1
        if before in rank and after in rank:
            change = "better" if rank[after] > rank[before] else "worse"
        else:
            change = "changed"
        lines.append(f"| {row['field']} | {before} | {after} | {change} |")
    if changed == 0:
        lines.append("| (no field changed result) | | | |")
    lines += ["", "| Result | A | B |", "|---|---|---|"]
    for name in RESULTS:
        lines.append(f"| {name} | {a['counts'].get(name, 0)} | {b['counts'].get(name, 0)} |")
    return "\n".join(lines)


def _force_utf8() -> None:
    """Sinhala must not crash a cp1252 Windows console: write UTF-8 (the .md and .json files are always UTF-8)."""
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8", errors="replace")
        except (AttributeError, ValueError, OSError):
            pass


def main(argv: Optional[List[str]] = None) -> int:
    _force_utf8()
    parser = argparse.ArgumentParser(description="Per-field extraction report (offline; reads files only, calls no service)")
    parser.add_argument("--write-template", metavar="PATH", help="write the empty 17-field ground-truth file and exit (refuses to overwrite)")
    parser.add_argument("--truth", metavar="PATH", help="the filled ground-truth JSON")
    parser.add_argument("--analysis", metavar="PATH", help="a saved /analyze response JSON")
    parser.add_argument("--label", default="", help="a name for this run, shown in the table")
    parser.add_argument("--json-out", metavar="PATH", help="also save the report as JSON (for --compare later)")
    parser.add_argument("--md-out", metavar="PATH", help="also save the table as a UTF-8 Markdown file")
    parser.add_argument("--compare", nargs=2, metavar=("A_JSON", "B_JSON"), help="compare two saved reports")
    args = parser.parse_args(argv)
    if args.write_template:
        target = Path(args.write_template)
        if target.exists():
            print(f"Refusing to overwrite {target}", file=sys.stderr)
            return 2
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(json.dumps(build_truth_template(), indent=2, ensure_ascii=False), encoding="utf-8")
        print(f"Wrote empty ground-truth template: {target}")
        return 0
    if args.compare:
        a, b = (json.loads(Path(p).read_text(encoding="utf-8")) for p in args.compare)
        print(compare_reports(a, b))
        return 0
    if not (args.truth and args.analysis):
        parser.error("give --truth and --analysis, or --compare, or --write-template")
    truth = json.loads(Path(args.truth).read_text(encoding="utf-8"))
    analysis = json.loads(Path(args.analysis).read_text(encoding="utf-8"))
    report = build_field_report(truth, analysis, label=args.label)
    table = render_table(report)
    print(table)
    if args.md_out:
        Path(args.md_out).write_text(table + "\n", encoding="utf-8")
    if args.json_out:
        Path(args.json_out).write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
