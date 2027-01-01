"""Per-field report. Offline; synthetic fixtures only; no OCR, no Gemini, no network."""

import json
import re
from pathlib import Path

from app.evaluation import field_report
from app.evaluation.field_report import build_field_report, build_truth_template, compare_reports, render_table
from app.semantic.catalog import CANONICAL_FIELDS

SETTINGS = {"ocr_pdf_dpi": 300, "tesseract_psm": "3", "tesseract_oem": "not set (Tesseract default)", "grounding_approximate_enabled": False}


def candidate(code, value, verified=True, quote="synthetic quote", page=1, warning=None):
    return {"field_code": code, "canonical_value": value, "is_evidence_verified": verified, "is_preferred": True, "rank": 1,
            "evidence": {"page_number": page, "quote": quote}, "validation_warning": warning}


def truth_entry(code, correct="", present=True, page=1, accepted=None):
    entry = {"code": code, "present_in_document": present, "correct_value": correct, "page": page, "quote": ""}
    if accepted is not None:
        entry["accepted_values"] = accepted
    return entry


def analysis(*candidates, language="sin+eng"):
    return {"language_mode": language, "preprocessed": True, "page_count": 1, "semantic_provider": "stub", "model_identifier": "test-model",
            "prompt_version": "test-prompt", "pages": [{"page_number": 1, "clean_text": "synthetic quote on a synthetic page"}],
            "all_candidates": list(candidates), "field_inventory": [{"field_code": c["field_code"], "status": "Extracted"} for c in candidates]}


def result_of(report, code):
    return next(r["result"] for r in report["rows"] if r["field"] == code)


def test_the_template_covers_exactly_the_17_catalogue_fields_and_prefills_nothing():
    template = build_truth_template()
    assert [f["code"] for f in template["fields"]] == list(CANONICAL_FIELDS)
    assert len(template["fields"]) == 17
    for f in template["fields"]:
        assert f["correct_value"] == "" and f["quote"] == "" and f["page"] is None and f["present_in_document"] is None
        assert f["description"] and f["expected_value_type"]


def test_each_of_the_five_results_is_reported():
    truth = {"fields": [truth_entry("applicant_name", "Test Person"), truth_entry("district", "Testland"), truth_entry("land_extent", "12"),
                        truth_entry("land_extent_unit", "acres")]}
    report = build_field_report(truth, analysis(
        candidate("applicant_name", "Test Person"),                       # exact
        candidate("district", "Wrongland"),                               # wrong value (grounded)
        candidate("land_extent", "12", verified=False),                   # ungrounded, value right
    ), settings_info=SETTINGS)                                            # land_extent_unit: nothing proposed -> missing
    assert result_of(report, "applicant_name") == "exact_match"
    assert result_of(report, "district") == "wrong_value"
    assert result_of(report, "land_extent") == "ungrounded"
    assert result_of(report, "land_extent_unit") == "missing"
    assert report["counts"] == {"exact_match": 1, "language_mismatch": 0, "wrong_value": 1, "ungrounded": 1, "missing": 1, "evaluated": 4,
                                "not_in_document": 0, "unlabelled": 0, "unexpected_prediction": 0}
    assert report["exact_match_rate"] == 0.25


def test_an_ungrounded_row_says_whether_the_value_was_right():
    truth = {"fields": [truth_entry("district", "Testland"), truth_entry("applicant_name", "Test Person")]}
    report = build_field_report(truth, analysis(candidate("district", "Testland", verified=False), candidate("applicant_name", "Someone Else", verified=False)), settings_info=SETTINGS)
    notes = {r["field"]: r["note"] for r in report["rows"]}
    assert "value is right" in notes["district"]
    assert "value differs" in notes["applicant_name"]


def test_comparison_is_conservative_case_and_spacing_only():
    truth = {"fields": [truth_entry("project_title", "Test  Project, Phase 1"), truth_entry("land_extent", "12"), truth_entry("district", "Testland")]}
    report = build_field_report(truth, analysis(candidate("project_title", "test project,phase 1"), candidate("land_extent", "12.0"), candidate("district", "Testland.")), settings_info=SETTINGS)
    assert result_of(report, "project_title") == "exact_match"      # case, spaces, spacing after a comma
    assert result_of(report, "land_extent") == "wrong_value"        # 12 vs 12.0 is NOT treated as equal
    assert result_of(report, "district") == "wrong_value"           # a trailing full stop is NOT ignored


def test_a_field_marked_absent_is_never_missing_and_a_prediction_for_it_is_flagged():
    truth = {"fields": [truth_entry("investment_amount", present=False), truth_entry("investment_currency", present=False)]}
    report = build_field_report(truth, analysis(candidate("investment_amount", "5000")), settings_info=SETTINGS)
    assert result_of(report, "investment_amount") == "not_in_document"
    assert result_of(report, "investment_currency") == "not_in_document"
    assert report["counts"]["missing"] == 0 and report["counts"]["evaluated"] == 0
    assert report["counts"]["not_in_document"] == 2 and report["counts"]["unexpected_prediction"] == 1
    assert report["exact_match_rate"] is None


def test_an_unlabelled_field_is_left_out_of_the_score_not_counted_as_missing():
    truth = {"fields": [truth_entry("district", present=None), truth_entry("land_extent", "", present=True)]}
    report = build_field_report(truth, analysis(), settings_info=SETTINGS)
    assert result_of(report, "district") == "unlabelled" and result_of(report, "land_extent") == "unlabelled"
    assert report["counts"]["unlabelled"] == 2 and report["counts"]["evaluated"] == 0


def test_the_table_is_pasteable_and_states_language_dpi_and_settings():
    truth = {"fields": [truth_entry("applicant_name", "Test Person")]}
    report = build_field_report(truth, analysis(candidate("applicant_name", "Test Person"), language="sin"), label="run A", settings_info=SETTINGS)
    table = render_table(report)
    assert "run A" in table and "OCR language mode: sin" in table and "DPI: 300" in table and "psm: 3" in table
    assert "| Field | Correct value | Proposed value |" in table
    assert "Exact match 1 | language mismatch 0 | wrong value 0 | ungrounded 0 | missing 0" in table
    assert not re.search(r"(?i)api[_ -]?key|secret|password", table)


def test_a_pipe_in_a_value_cannot_break_the_table():
    truth = {"fields": [truth_entry("project_title", "A | B")]}
    table = render_table(build_field_report(truth, analysis(candidate("project_title", "A | B")), settings_info=SETTINGS))
    row = next(line for line in table.splitlines() if line.startswith("| project_title"))
    assert row.count("|") == 10


def test_compare_shows_only_changed_fields_and_labels_better_or_worse():
    truth = {"fields": [truth_entry("applicant_name", "Test Person"), truth_entry("district", "Testland"), truth_entry("land_extent", "12")]}
    a = build_field_report(truth, analysis(candidate("applicant_name", "Test Person"), candidate("district", "Testland", verified=False), candidate("land_extent", "12")), "before", SETTINGS)
    b = build_field_report(truth, analysis(candidate("applicant_name", "Test Person"), candidate("district", "Testland"), candidate("land_extent", "13")), "after", SETTINGS)
    text = compare_reports(a, b)
    assert "| district | ungrounded | exact_match | better |" in text
    assert "| land_extent | exact_match | wrong_value | worse |" in text
    assert "applicant_name" not in text.split("| Result | A | B |")[0].split("| Field | A | B | Change |")[1]


def test_the_cli_writes_the_template_once_and_refuses_to_overwrite(tmp_path):
    target = tmp_path / "gt.json"
    assert field_report.main(["--write-template", str(target)]) == 0
    assert len(json.loads(target.read_text(encoding="utf-8"))["fields"]) == 17
    assert field_report.main(["--write-template", str(target)]) == 2


def test_the_cli_reads_two_files_and_saves_json(tmp_path, capsys):
    truth = tmp_path / "truth.json"; saved = tmp_path / "analysis.json"; out = tmp_path / "report.json"
    truth.write_text(json.dumps({"fields": [truth_entry("applicant_name", "Test Person")]}), encoding="utf-8")
    saved.write_text(json.dumps(analysis(candidate("applicant_name", "Test Person"))), encoding="utf-8")
    assert field_report.main(["--truth", str(truth), "--analysis", str(saved), "--label", "t", "--json-out", str(out)]) == 0
    assert "Exact match 1" in capsys.readouterr().out
    assert json.loads(out.read_text(encoding="utf-8"))["counts"]["exact_match"] == 1


def test_the_module_cannot_call_ocr_or_a_model_or_the_network():
    source = Path(field_report.__file__).read_text(encoding="utf-8")
    imports = "\n".join(line for line in source.splitlines() if re.match(r"\s*(import|from)\s", line))
    for forbidden in ("requests", "httpx", "urllib", "pytesseract", "genai", "ollama", "socket", "subprocess", "gemini"):
        assert forbidden not in imports, forbidden


def test_the_existing_runner_and_api_do_not_import_the_report():
    root = Path(field_report.__file__).resolve().parent.parent
    for name in ("evaluation/runner.py", "api/endpoints.py", "main.py"):
        assert "field_report" not in (root / name).read_text(encoding="utf-8"), name


# ---- Batch 8: joiners, accepted values, language mismatch, UTF-8 output -----------------------------------

ZWNJ, ZWJ = "\u200c", "\u200d"
SINHALA_A = "\u0d9a\u0dd2\u0dc0\u0dd4\u0dbd"      # Sinhala letters, synthetic word
SINHALA_B = "\u0db4\u0dd4\u0dad\u0dca\u0dad\u0dbd\u0db8"


def test_invisible_joiners_are_ignored_on_both_sides():
    truth = {"fields": [truth_entry("project_title", f"Test{ZWNJ} Estate")]}
    for proposed in (f"Test Estate", f"Test{ZWNJ} Estate", f"Te{ZWJ}st Estate{ZWNJ}"):
        report = build_field_report(truth, analysis(candidate("project_title", proposed)), settings_info=SETTINGS)
        assert result_of(report, "project_title") == "exact_match", proposed


def test_a_real_difference_next_to_a_joiner_is_still_wrong():
    truth = {"fields": [truth_entry("project_title", f"Test{ZWNJ} Estate")]}
    report = build_field_report(truth, analysis(candidate("project_title", "Test Estates")), settings_info=SETTINGS)
    assert result_of(report, "project_title") == "wrong_value"


def test_an_accepted_value_counts_as_exact_and_says_so():
    truth = {"fields": [truth_entry("land_extent_unit", "acres", accepted=["Acre", "ac"])]}
    report = build_field_report(truth, analysis(candidate("land_extent_unit", "ACRE")), settings_info=SETTINGS)
    row = report["rows"][0]
    assert row["result"] == "exact_match" and "accepted value" in row["note"]
    other = build_field_report(truth, analysis(candidate("land_extent_unit", "hectares")), settings_info=SETTINGS)
    assert result_of(other, "land_extent_unit") == "wrong_value"


def test_the_old_format_without_accepted_values_still_works_and_blank_entries_are_ignored():
    old = {"fields": [truth_entry("district", "Testland")]}
    assert result_of(build_field_report(old, analysis(candidate("district", "Testland")), settings_info=SETTINGS), "district") == "exact_match"
    blank = {"fields": [truth_entry("district", "Testland", accepted=["", "  ", None])]}
    assert result_of(build_field_report(blank, analysis(candidate("district", "")), settings_info=SETTINGS), "district") != "exact_match"


def test_latin_where_sinhala_was_expected_is_a_language_mismatch_and_the_reverse():
    truth = {"fields": [truth_entry("district", SINHALA_B)]}
    report = build_field_report(truth, analysis(candidate("district", "Puttalam")), settings_info=SETTINGS)
    assert result_of(report, "district") == "language_mismatch"
    assert report["counts"]["language_mismatch"] == 1 and report["counts"]["wrong_value"] == 0
    assert "script" in report["rows"][0]["note"]
    reverse = build_field_report({"fields": [truth_entry("district", "Puttalam")]}, analysis(candidate("district", SINHALA_B)), settings_info=SETTINGS)
    assert result_of(reverse, "district") == "language_mismatch"


def test_same_script_and_mixed_script_differences_stay_wrong_value():
    same = build_field_report({"fields": [truth_entry("district", SINHALA_B)]}, analysis(candidate("district", SINHALA_A)), settings_info=SETTINGS)
    assert result_of(same, "district") == "wrong_value"
    mixed = build_field_report({"fields": [truth_entry("district", SINHALA_B)]}, analysis(candidate("district", f"Puttalam {SINHALA_A}")), settings_info=SETTINGS)
    assert result_of(mixed, "district") == "wrong_value"


def test_an_accepted_value_in_the_proposed_script_prevents_a_language_mismatch():
    truth = {"fields": [truth_entry("district", SINHALA_B, accepted=["Puttalam"])]}
    report = build_field_report(truth, analysis(candidate("district", "Puttalam")), settings_info=SETTINGS)
    assert result_of(report, "district") == "exact_match"


def test_an_ungrounded_language_mismatch_stays_ungrounded():
    truth = {"fields": [truth_entry("district", SINHALA_B)]}
    report = build_field_report(truth, analysis(candidate("district", "Puttalam", verified=False)), settings_info=SETTINGS)
    assert result_of(report, "district") == "ungrounded"


def test_language_mismatch_is_not_counted_as_exact_and_shows_in_the_table_footer():
    truth = {"fields": [truth_entry("district", SINHALA_B), truth_entry("land_extent", "12")]}
    report = build_field_report(truth, analysis(candidate("district", "Puttalam"), candidate("land_extent", "12")), settings_info=SETTINGS)
    assert report["exact_match_rate"] == 0.5
    assert "language mismatch 1" in render_table(report)


def test_the_template_has_an_empty_accepted_values_list():
    assert all(f["accepted_values"] == [] for f in build_truth_template()["fields"])


def test_compare_ranks_language_mismatch_between_exact_and_wrong():
    truth = {"fields": [truth_entry("district", SINHALA_B)]}
    wrong = build_field_report(truth, analysis(candidate("district", SINHALA_A)), label="A", settings_info=SETTINGS)
    mismatch = build_field_report(truth, analysis(candidate("district", "Puttalam")), label="B", settings_info=SETTINGS)
    assert "better" in compare_reports(wrong, mismatch)


def test_the_cli_prints_sinhala_on_a_cp1252_console_and_writes_md_as_utf8(tmp_path):
    import subprocess, sys
    truth_path, analysis_path, md_path = tmp_path / "t.json", tmp_path / "a.json", tmp_path / "r.md"
    truth_path.write_text(json.dumps({"fields": [truth_entry("district", SINHALA_B)]}, ensure_ascii=False), encoding="utf-8")
    analysis_path.write_text(json.dumps(analysis(candidate("district", SINHALA_B)), ensure_ascii=False), encoding="utf-8")
    service_root = Path(field_report.__file__).resolve().parents[2]
    env = {**__import__("os").environ, "PYTHONIOENCODING": "cp1252"}     # the failing Windows console encoding
    done = subprocess.run([sys.executable, "-m", "app.evaluation.field_report", "--truth", str(truth_path), "--analysis", str(analysis_path),
                           "--md-out", str(md_path)], cwd=service_root, env=env, capture_output=True)
    assert done.returncode == 0, done.stderr.decode("utf-8", "replace")[-300:]
    assert SINHALA_B in done.stdout.decode("utf-8")
    assert SINHALA_B in md_path.read_text(encoding="utf-8")


# ---- Batch 9: every run is scored twice, canonical value and raw value ----------------------------------------

def raw_candidate(code, canonical, raw, verified=True):
    c = candidate(code, canonical, verified=verified)
    c["raw_value"] = raw
    return c


def row_of(report, code):
    return next(r for r in report["rows"] if r["field"] == code)


def test_raw_is_exact_when_the_validator_turned_the_value_into_english():
    truth = {"fields": [truth_entry("district", SINHALA_B)]}
    report = build_field_report(truth, analysis(raw_candidate("district", "Puttalam", SINHALA_B)), settings_info=SETTINGS)
    row = row_of(report, "district")
    assert row["result"] == "language_mismatch" and row["raw_result"] == "exact_match" and row["raw_predicted"] == SINHALA_B
    assert report["counts"]["exact_match"] == 0 and report["raw_counts"]["exact_match"] == 1
    assert report["usable"] == 1 and report["raw_usable"] == 1


def test_raw_scoring_uses_the_same_rules_joiners_accepted_values_and_language():
    truth = {"fields": [truth_entry("project_title", f"Test{ZWNJ} Estate"), truth_entry("land_extent_unit", "acres", accepted=["Acre"]),
                        truth_entry("district", SINHALA_B)]}
    report = build_field_report(truth, analysis(
        raw_candidate("project_title", "x", "Test Estate"),
        raw_candidate("land_extent_unit", "x", "ACRE"),
        raw_candidate("district", "x", "Puttalam"),
    ), settings_info=SETTINGS)
    assert row_of(report, "project_title")["raw_result"] == "exact_match"
    unit = row_of(report, "land_extent_unit")
    assert unit["raw_result"] == "exact_match" and "accepted value" in unit["raw_note"]
    assert row_of(report, "district")["raw_result"] == "language_mismatch"


def test_a_different_raw_value_is_wrong_even_when_the_canonical_value_is_right():
    truth = {"fields": [truth_entry("land_extent_unit", "acres")]}
    report = build_field_report(truth, analysis(raw_candidate("land_extent_unit", "acres", "hectares")), settings_info=SETTINGS)
    row = row_of(report, "land_extent_unit")
    assert row["result"] == "exact_match" and row["raw_result"] == "wrong_value"


def test_a_missing_raw_value_falls_back_to_the_canonical_value():
    truth = {"fields": [truth_entry("district", "Testland")]}
    for c in (candidate("district", "Testland"), raw_candidate("district", "Testland", "")):
        row = row_of(build_field_report(truth, analysis(c), settings_info=SETTINGS), "district")
        assert row["raw_result"] == "exact_match" and row["raw_predicted"] == "Testland"


def test_ungrounded_missing_and_absent_fields_are_the_same_for_raw():
    truth = {"fields": [truth_entry("district", "Testland"), truth_entry("land_extent", "12"), truth_entry("applicant_name", "", present=False)]}
    report = build_field_report(truth, analysis(raw_candidate("district", "Testland", "Testland", verified=False)), settings_info=SETTINGS)
    assert row_of(report, "district")["raw_result"] == "ungrounded"
    assert row_of(report, "land_extent")["raw_result"] == "missing"
    assert row_of(report, "applicant_name")["raw_result"] == "not_in_document"
    assert report["raw_counts"]["ungrounded"] == 1 and report["raw_counts"]["missing"] == 1


def test_the_old_keys_are_unchanged_and_the_raw_keys_are_additions():
    truth = {"fields": [truth_entry("applicant_name", "Test Person")]}
    report = build_field_report(truth, analysis(candidate("applicant_name", "Test Person")), settings_info=SETTINGS)
    assert set(report["counts"]) == {"exact_match", "language_mismatch", "wrong_value", "ungrounded", "missing", "evaluated",
                                     "not_in_document", "unlabelled", "unexpected_prediction"}
    assert {"raw_counts", "raw_usable", "usable", "raw_exact_match_rate"} <= set(report)


def test_the_table_has_raw_columns_and_a_raw_and_usable_footer():
    truth = {"fields": [truth_entry("district", SINHALA_B)]}
    table = render_table(build_field_report(truth, analysis(raw_candidate("district", "Puttalam", SINHALA_B)), settings_info=SETTINGS))
    assert "| Result | Raw value | Raw result |" in table
    assert "Usable (exact + language mismatch) 1" in table
    assert "Raw value scoring (what the model copied): exact match 1" in table and "usable 1" in table
    assert "| Field | Correct value | Proposed value |" in table


def test_an_old_report_json_without_raw_keys_still_renders():
    truth = {"fields": [truth_entry("district", "Testland")]}
    report = build_field_report(truth, analysis(candidate("district", "Testland")), settings_info=SETTINGS)
    for key in ("raw_counts", "raw_usable", "usable", "raw_exact_match_rate"):
        report.pop(key)
    for row in report["rows"]:
        row.pop("raw_result"); row.pop("raw_predicted"); row.pop("raw_note")
    assert "district" in render_table(report)
