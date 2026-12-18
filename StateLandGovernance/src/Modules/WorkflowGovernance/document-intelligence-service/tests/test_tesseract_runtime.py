"""Local acceptance tests for the real Tesseract runtime and language packs."""

import io
from pathlib import Path

import pymupdf
import pytest
from PIL import Image, ImageDraw, ImageFont
from fastapi.testclient import TestClient

from app.evaluation.metrics import evaluate_ocr_pair
from app.ocr.engine import OCREngine
from app.main import app


pytestmark = pytest.mark.integration

FONT_PATH = Path(r"C:\Windows\Fonts\Nirmala.ttc")


def _image_only_pdf(text: str) -> bytes:
    if not FONT_PATH.exists():
        pytest.skip("Nirmala UI font required for Windows multilingual OCR acceptance")
    image = Image.new("RGB", (2200, 700), "white")
    draw = ImageDraw.Draw(image)
    font = ImageFont.truetype(str(FONT_PATH), 76)
    draw.multiline_text((100, 100), text, font=font, fill="black", spacing=35)
    png = io.BytesIO()
    image.save(png, format="PNG")

    document = pymupdf.open()
    page = document.new_page(width=1100, height=350)
    page.insert_image(page.rect, stream=png.getvalue())
    assert page.get_text().strip() == ""
    pdf = document.tobytes()
    document.close()
    return pdf


def _ready_engine() -> OCREngine:
    engine = OCREngine()
    health = engine.check_health()
    if not health.tesseract_available:
        pytest.skip("Tesseract runtime is not installed")
    if not health.scanned_ocr_english_available or not health.scanned_ocr_sinhala_available:
        pytest.skip("English and Sinhala traineddata are required")
    return engine


def test_real_english_scanned_pdf_ocr():
    reference = "STATE LAND LEASE APPLICATION\nREFERENCE NUMBER 2026 1042"
    result = _ready_engine().process_document(
        _image_only_pdf(reference), "application/pdf", "eng", preprocess=False,
        request_id="runtime-eng",
    )
    assert result.page_count == 1
    assert result.pages[0].page_number == 1
    assert result.pages[0].text.strip()
    assert "STATE LAND LEASE" in result.pages[0].text.upper()
    metrics = evaluate_ocr_pair(reference, result.pages[0].text)
    assert metrics["normalized"]["cer"] < 0.35
    assert metrics["normalized"]["wer"] < 0.50


def test_real_sinhala_scanned_pdf_ocr_preserves_unicode():
    reference = "ශ්‍රී ලංකා රජයේ ඉඩම් අයදුම්පත\nඉඩම් අංකය 2026 1042"
    result = _ready_engine().process_document(
        _image_only_pdf(reference), "application/pdf", "sin", preprocess=False,
        request_id="runtime-sin",
    )
    text = result.pages[0].text
    assert text.strip()
    assert any("\u0d80" <= character <= "\u0dff" for character in text)
    metrics = evaluate_ocr_pair(reference, text)
    assert metrics["counts"]["hypothesis_characters"] > 0


def test_real_mixed_sinhala_english_scanned_pdf_ocr():
    reference = "ශ්‍රී ලංකා STATE LAND\nඉඩම් REFERENCE 2026 1042"
    result = _ready_engine().process_document(
        _image_only_pdf(reference), "application/pdf", "sin+eng", preprocess=False,
        request_id="runtime-mixed",
    )
    text = result.pages[0].text
    assert text.strip()
    assert any("\u0d80" <= character <= "\u0dff" for character in text)
    assert any(character.isascii() and character.isalpha() for character in text)


def test_real_scanned_pdf_reaches_governed_analysis_contract():
    reference = (
        "Applicant Name: Nimal Perera\n"
        "Project Title: State Land Agriculture Project\n"
        "District: Colombo\n"
        "Land Extent: 2 acres"
    )
    response = TestClient(app).post(
        "/v1/analyze",
        files={"file": ("scanned-proposal.pdf", _image_only_pdf(reference), "application/pdf")},
        params={"language_mode": "eng", "preprocess": False, "semantic_provider": "stub"},
        headers={"X-Request-ID": "runtime-governed-analysis"},
    )
    assert response.status_code == 200, response.text
    payload = response.json()
    assert payload["page_count"] == 1
    assert payload["pages"][0]["page_number"] == 1
    assert payload["pages"][0]["text"].strip()
    assert len(payload["field_inventory"]) == 17
    assert any(item["status"] != "Missing" for item in payload["field_inventory"])
