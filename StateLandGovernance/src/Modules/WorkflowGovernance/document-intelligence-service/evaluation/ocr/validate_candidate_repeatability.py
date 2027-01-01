"""Repeatability validation for the fixed C3 OCR baseline and balanced candidate."""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from collections import Counter
from pathlib import Path

import pymupdf
import pytesseract
from PIL import Image

SERVICE_ROOT = Path(__file__).resolve().parent.parent.parent
if str(SERVICE_ROOT) not in sys.path:
    sys.path.insert(0, str(SERVICE_ROOT))

from app.ocr.engine import OCREngine, normalize_ocr_text
from app.ocr.preprocessor import ImagePreprocessor
from evaluation.ocr.evaluate_ocr import GROUND_TRUTH_DIR, compute_cer, compute_wer, normalize_strict, normalize_whitespace

PAGES = (3, 5, 14)
TOKEN_PATTERN = re.compile(r"(?<!\w)(?:\d[\d,./-]*\d|\d)(?!\w)")


def render(pdf: Path) -> dict[int, Image.Image]:
    document = pymupdf.open(str(pdf))
    images = {}
    try:
        for page_number in PAGES:
            pix = document.load_page(page_number - 1).get_pixmap(dpi=300)
            images[page_number] = Image.frombytes("RGB", [pix.width, pix.height], pix.samples)
    finally:
        document.close()
    return images


def candidate_image(image: Image.Image):
    gray = ImagePreprocessor.to_grayscale(ImagePreprocessor.to_numpy(image))
    return ImagePreprocessor.deskew(ImagePreprocessor.threshold_otsu(gray))


def tokens(text: str) -> list[str]:
    return TOKEN_PATTERN.findall(normalize_whitespace(text))


def numeric_score(reference: str, hypothesis: str) -> tuple[int, int, float]:
    expected, actual = tokens(reference), Counter(tokens(hypothesis))
    matched = 0
    for token in expected:
        if actual[token] > 0:
            matched += 1
            actual[token] -= 1
    return matched, len(expected), matched / len(expected) if expected else 1.0


def execute(images: dict[int, Image.Image], profile: str) -> dict:
    pages = []
    for page_number in PAGES:
        reference = (GROUND_TRUTH_DIR / f"proposal1_page{page_number:02d}.txt").read_text(encoding="utf-8").strip()
        image = ImagePreprocessor.preprocess(images[page_number]) if profile == "current" else candidate_image(images[page_number])
        raw = pytesseract.image_to_string(image, lang="sin+eng", config="--oem 3 --psm 3")
        cleaned = normalize_ocr_text(raw)
        strict_ref, strict_hyp = normalize_strict(reference), normalize_strict(cleaned)
        ws_ref, ws_hyp = normalize_whitespace(reference), normalize_whitespace(cleaned)
        char_result, word_result, ws_result = compute_cer(strict_ref, strict_hyp), compute_wer(strict_ref, strict_hyp), compute_cer(ws_ref, ws_hyp)
        matched, expected, numeric_accuracy = numeric_score(reference, cleaned)
        pages.append({"page": page_number, "raw_text": raw, "raw_sha256": hashlib.sha256(raw.encode("utf-8")).hexdigest(),
            "cer": char_result.error_rate, "wer": word_result.error_rate, "ws_cer": ws_result.error_rate,
            "char_edits": char_result.total_edits, "ref_chars": char_result.ref_count,
            "word_edits": word_result.total_edits, "ref_words": word_result.ref_count,
            "ws_char_edits": ws_result.total_edits, "ws_ref_chars": ws_result.ref_count,
            "expected_tokens": tokens(reference), "observed_tokens": tokens(cleaned),
            "numeric_matched": matched, "numeric_expected": expected, "numeric_accuracy": numeric_accuracy})
    return {"profile": profile, "language": "sin+eng", "psm": 3, "oem": 3, "pages": pages,
        "overall_cer": sum(p["char_edits"] for p in pages) / sum(p["ref_chars"] for p in pages),
        "overall_ws_cer": sum(p["ws_char_edits"] for p in pages) / sum(p["ws_ref_chars"] for p in pages),
        "overall_wer": sum(p["word_edits"] for p in pages) / sum(p["ref_words"] for p in pages),
        "numeric_accuracy": sum(p["numeric_matched"] for p in pages) / sum(p["numeric_expected"] for p in pages)}


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--pdf", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    engine = OCREngine()
    engine.validate_language_availability("sin+eng")
    images = render(args.pdf)
    baseline = execute(images, "current")
    candidate_run_1 = execute(images, "gray_otsu")
    candidate_run_2 = execute(images, "gray_otsu")
    equality = [{"page": first["page"], "exact_text_equal": first["raw_text"] == second["raw_text"],
        "different_characters": compute_cer(first["raw_text"], second["raw_text"]).total_edits,
        "numeric_tokens_equal": first["observed_tokens"] == second["observed_tokens"]}
        for first, second in zip(candidate_run_1["pages"], candidate_run_2["pages"])]
    result = {"pdf_sha256": hashlib.sha256(args.pdf.read_bytes()).hexdigest(), "baseline": baseline,
        "candidate_run_1": candidate_run_1, "candidate_run_2": candidate_run_2, "repeatability": equality}
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    summary = {key: {metric: round(result[key][metric] * 100, 4) for metric in
        ("overall_cer", "overall_ws_cer", "overall_wer", "numeric_accuracy")}
        for key in ("baseline", "candidate_run_1", "candidate_run_2")}
    print(json.dumps({"summary": summary, "repeatability": equality}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
