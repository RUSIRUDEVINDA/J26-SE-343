"""Experiment E: approximate quote location. Offline; synthetic text only; no OCR, no Gemini."""

import pytest

from app.core.config import Settings, settings
from app.semantic.grounding import find_approximate_offsets, ground_evidence

PAGE = "SYNTHETIC TEST PAGE. The applicant requests a lease of 12 acres at Testville for 30 years. Signed at Testville."
NOISY = "requests a lease of 12 acres at Testvile for 30 years"          # one OCR slip inside the quote
SINHALA_PAGE = "මෙම අයදුම්පත්‍රය අක්කර 12 ක් බදු ගැනීම සඳහා ඉදිරිපත් කර ඇත."
SINHALA_NOISY = "මෙම අයදුම්පත්‍රය අක්කර 12 ක් බදු ගැනීම සදහා ඉදිරිපත් කර ඇත"   # one letter differs


def test_it_is_off_by_default_in_the_settings_class():
    assert Settings.model_fields["grounding_approximate_enabled"].default is False
    assert Settings.model_fields["grounding_approximate_min_similarity"].default == 0.90


def test_with_the_setting_off_a_noisy_quote_is_exactly_as_unverified_as_before():
    g = ground_evidence({1: PAGE}, 1, NOISY, approximate=False)
    assert g.is_verified is False
    assert g.is_approximate is False and g.approximate_similarity is None and g.approximate_text is None
    assert g.start_offset is None and g.end_offset is None
    assert "NOT found" in g.warning


def test_an_exact_quote_is_verified_and_never_labelled_approximate():
    g = ground_evidence({1: PAGE}, 1, "requests a lease of 12 acres at Testville", approximate=True)
    assert g.is_verified is True and g.is_approximate is False


def test_a_noisy_quote_is_located_but_never_verified():
    g = ground_evidence({1: PAGE}, 1, NOISY, approximate=True)
    assert g.is_verified is False                      # the one rule that must never change
    assert g.is_approximate is True
    assert g.approximate_similarity >= 0.90
    assert "APPROXIMATE" in g.warning and "officer must confirm" in g.warning
    assert PAGE[g.start_offset:g.end_offset] == g.approximate_text
    assert "Testville" in g.approximate_text


def test_the_setting_on_is_read_from_the_service_settings_when_not_passed(monkeypatch):
    monkeypatch.setattr(settings, "grounding_approximate_enabled", True)
    assert ground_evidence({1: PAGE}, 1, NOISY).is_approximate is True
    monkeypatch.setattr(settings, "grounding_approximate_enabled", False)
    assert ground_evidence({1: PAGE}, 1, NOISY).is_approximate is False


def test_a_changed_number_is_never_accepted_as_a_near_match():
    # 12 acres vs 13 acres is a different fact, however similar the sentence is.
    assert find_approximate_offsets(PAGE, "requests a lease of 13 acres at Testville for 30 years") is None
    assert find_approximate_offsets(PAGE, "requests a lease of 12 acres at Testville for 3O years") is None  # letter O for digit 0 changes the digit groups
    assert ground_evidence({1: PAGE}, 1, "requests a lease of 13 acres at Testville for 30 years", approximate=True).is_approximate is False


def test_ascii_and_sinhala_lith_digits_count_as_the_same_number():
    # U+0DE7 U+0DE8 are Sinhala Lith digits 1 and 2: the same number as "12", so the guard compares values, not glyphs.
    sinhala_digits_quote = "requests a lease of \u0de7\u0de8 acres at Testvile for 30 years"
    assert find_approximate_offsets(PAGE, sinhala_digits_quote) is not None
    different_number = "requests a lease of \u0de7\u0de9 acres at Testvile for 30 years"   # 13
    assert find_approximate_offsets(PAGE, different_number) is None


def test_a_short_quote_is_too_easy_to_match_by_chance():
    assert find_approximate_offsets(PAGE, "lease of") is None
    assert find_approximate_offsets(PAGE, "Testvile") is None


def test_an_unrelated_quote_finds_nothing():
    assert find_approximate_offsets(PAGE, "completely different words about something else entirely") is None


def test_empty_inputs_return_none():
    assert find_approximate_offsets("", NOISY) is None
    assert find_approximate_offsets(PAGE, "") is None
    assert find_approximate_offsets(PAGE, "   ") is None


def test_a_quote_that_exists_on_another_page_keeps_its_wrong_page_warning():
    g = ground_evidence({1: "unrelated first page", 2: PAGE}, 1, "requests a lease of 12 acres at Testville", approximate=True)
    assert g.is_verified is False and g.is_approximate is False
    assert "found on page(s) [2]" in g.warning


def test_a_stricter_threshold_is_honoured(monkeypatch):
    monkeypatch.setattr(settings, "grounding_approximate_min_similarity", 0.995)
    assert ground_evidence({1: PAGE}, 1, NOISY, approximate=True).is_approximate is False


def test_sinhala_text_with_one_wrong_letter_is_located_not_verified():
    g = ground_evidence({1: SINHALA_PAGE}, 1, SINHALA_NOISY, approximate=True)
    assert g.is_verified is False
    assert g.is_approximate is True
    assert SINHALA_PAGE[g.start_offset:g.end_offset] == g.approximate_text


@pytest.mark.parametrize("quote", [NOISY, SINHALA_NOISY, "requests a lease of 12 acres at Testvile for 30 yrs"])
def test_is_verified_is_never_true_for_an_approximate_result(quote):
    for page in (PAGE, SINHALA_PAGE):
        g = ground_evidence({1: page}, 1, quote, approximate=True)
        assert not (g.is_approximate and g.is_verified)
