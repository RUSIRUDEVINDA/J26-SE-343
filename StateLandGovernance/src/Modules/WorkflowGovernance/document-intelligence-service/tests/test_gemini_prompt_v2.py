"""Prompt v2 (verbatim values, per-field rules) and the optional Gemini seed. Offline: no network, no OCR, no Gemini."""

import json
from unittest.mock import MagicMock, patch

import pytest

from app.core.config import Settings, settings
from app.semantic.catalog import CANONICAL_FIELDS
from app.semantic.gemini_client import GeminiClient
from app.semantic.gemini_extractor import GEMINI_PROMPT_VERSION, GEMINI_SYSTEM_INSTRUCTION as PROMPT, GeminiSemanticExtractor


def rule(field_code):
    """The prompt's rule text for one field: from its bullet to the next bullet."""
    marker = f"\n- {field_code}:"
    start = PROMPT.index(marker) + 1
    end = PROMPT.find("\n- ", start + 3)
    return PROMPT[start:end if end != -1 else len(PROMPT)]


def test_the_prompt_version_is_v3():
    assert GEMINI_PROMPT_VERSION == "gemini-3.8-flash-proposal-v3"
    assert "v1" not in GEMINI_PROMPT_VERSION and "v2" not in GEMINI_PROMPT_VERSION


def test_the_general_verbatim_rule_is_present_and_not_specific_to_one_document():
    assert "Copy every value exactly as written in the document, in the document's own script and language." in PROMPT
    assert "Never translate, transliterate or normalise." in PROMPT
    assert "If the document is in Sinhala, the value is Sinhala." in PROMPT
    assert "Proposal1" not in PROMPT


def test_english_is_confined_to_the_helper_field():
    assert "ENGLISH NORMALIZATION" not in PROMPT
    assert "belongs ONLY in 'normalizedEnglishValue'" in PROMPT


def test_every_catalogue_field_still_has_a_rule():
    for code in CANONICAL_FIELDS:
        assert rule(code).strip(), code


@pytest.mark.parametrize("code", ["applicant_type", "district", "divisional_secretariat_division", "land_extent", "land_extent_unit",
                                  "investment_currency", "investment_amount", "proposed_land_use"])
def test_the_fields_that_had_english_forced_now_say_copy_as_written(code):
    assert any(phrase in rule(code) for phrase in ("as written", "as the document words it", "as printed", "exactly as"))


def test_old_english_forcing_wording_is_gone():
    assert "Standardized unit" not in PROMPT
    assert "Canonical Sri Lankan administrative district" not in PROMPT
    assert "'Individual', 'Private Company', 'Public Company'" not in PROMPT
    assert "Currency of investment ('LKR', 'USD', etc.)" not in PROMPT


def test_applicant_type_is_the_label_as_written_not_a_guess_and_omitted_without_one():
    r = rule("applicant_type")
    assert "exactly as the document words it" in r and "Do NOT guess" in r and "omit the field" in r


def test_land_extent_unit_keeps_the_documents_own_word():
    r = rule("land_extent_unit")
    assert "exactly as written" in r and "Do NOT replace it with an English unit name" in r and "Sinhala" in r


def test_investment_currency_is_not_replaced_by_an_iso_code():
    r = rule("investment_currency")
    assert "exactly as printed" in r and "Do NOT replace it with an ISO code" in r


def test_investment_amount_is_the_overall_project_cost_total_and_never_operating_income_or_profit_totals():
    r = rule("investment_amount")
    assert "TOTAL of the overall project cost" in r and "land, buildings, machinery" in r and "with its separators exactly as written" in r
    for banned in ("annual operating-cost totals", "income or turnover totals", "profit totals", "loan amounts"):
        assert banned in r
    assert "If the document has no such total, omit the field." in r


def test_return_nothing_rather_than_guess_is_kept():
    assert "Do NOT invent, assume, or hallucinate values." in PROMPT
    assert "OMIT it from 'extractedFields'" in PROMPT
    assert "you MUST provide an exact, verbatim quote" in PROMPT
    assert "If you cannot find a verbatim quote in the OCR text, do NOT extract the field." in PROMPT


def test_the_prompt_sent_to_gemini_is_the_v2_text():
    client = MagicMock()
    client.model_name = "test-model"
    client.generate_content.return_value = {"documentClassification": {"code": "LeaseProposal", "confidence": 0.9}, "extractedFields": []}
    GeminiSemanticExtractor(client=client).extract([{"page_number": 1, "text": "synthetic page text"}])
    assert client.generate_content.call_args.kwargs["system_instruction"] == PROMPT
    assert client.generate_content.call_args.kwargs["temperature"] == 0.0


# ---- optional seed: off by default, sent only when configured --------------------------------------------------

def _payload_of_one_call(monkeypatch, seed):
    monkeypatch.setattr(settings, "gemini_seed", seed)
    response = MagicMock()
    response.status_code = 200
    response.json.return_value = {"candidates": [{"content": {"parts": [{"text": json.dumps({"ok": True})}]}}]}
    with patch("httpx.Client.post", return_value=response) as post:
        GeminiClient(api_key="test-valid-key").generate_content("synthetic prompt")
    return post.call_args.kwargs["json"]["generationConfig"]


def test_the_seed_is_off_by_default():
    assert Settings.model_fields["gemini_seed"].default is None


def test_no_seed_is_sent_when_unset_and_temperature_stays_zero(monkeypatch):
    config = _payload_of_one_call(monkeypatch, None)
    assert "seed" not in config and config["temperature"] == 0.0


def test_a_configured_seed_is_sent(monkeypatch):
    assert _payload_of_one_call(monkeypatch, 7)["seed"] == 7


def test_a_zero_seed_is_still_sent(monkeypatch):
    assert _payload_of_one_call(monkeypatch, 0)["seed"] == 0


# ---- prompt v3: evidence quotes are contiguous; on forms quote only the value --------------------------------------

def principle_1():
    start = PROMPT.index("1. ORIGINAL OCR IS AUTHORITATIVE EVIDENCE:")
    return PROMPT[start:PROMPT.index("2. VERBATIM VALUES")]


def test_a_quote_must_be_one_contiguous_string_from_a_single_place():
    p = principle_1()
    assert "EACH QUOTE IS ONE CONTIGUOUS STRING" in p and "character for character" in p
    assert "Never join text from different lines, table cells or columns into one quote" in p
    assert "never add, repair, reorder or leave out words" in p


def test_on_forms_only_the_value_is_quoted_never_a_label_joined_to_a_value():
    p = principle_1()
    assert "all the labels first and all the values later" in p
    assert "NOT adjacent" in p
    assert "quote ONLY the value" in p and "never a label joined to a value" in p
    assert "short quote that is exactly the value is better than a long quote that is not contiguous" in p


def test_adjacent_labels_units_and_currency_stay_in_the_quote():
    p = principle_1()
    assert "KEEP WHAT IS ADJACENT" in p
    assert "unit written after a number" in p and "currency beside an amount" in p
    assert "Drop only the words that are separated from the value by other text or by a line break" in p


def test_a_value_that_cannot_be_quoted_contiguously_is_not_extracted():
    assert "do NOT extract the field" in principle_1().split("EACH QUOTE")[1]


def test_the_quote_rules_are_general_and_name_no_document_or_field_value():
    p = principle_1()
    for specific in ("Proposal", "Leo", "Puttalam", "Anuradhapura", "\u0d85\u0db1\u0dd4\u0dbb\u0dcf\u0db0\u0db4\u0dd4\u0dbb"):
        assert specific not in p


def test_all_earlier_rules_are_still_there():
    assert "If you cannot find a verbatim quote in the OCR text, do NOT extract the field." in PROMPT
    assert "Copy every value exactly as written in the document, in the document's own script and language." in PROMPT
    assert "belongs ONLY in 'normalizedEnglishValue'" in PROMPT
    assert "Do NOT invent, assume, or hallucinate values." in PROMPT
    assert "If the document has no such total, omit the field." in PROMPT
    for code in CANONICAL_FIELDS:
        assert rule(code).strip(), code
