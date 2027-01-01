"""Deterministic evidence validation and grounding against source OCR text."""

import difflib
import re
import unicodedata
from dataclasses import dataclass
from typing import Dict, List, Optional, Tuple


@dataclass(frozen=True)
class GroundedEvidence:
    """Validated evidence span grounded in source OCR text."""

    page_number: int
    quote: str
    start_offset: Optional[int]
    end_offset: Optional[int]
    is_verified: bool
    warning: Optional[str] = None
    # Experiment E. An approximate match only LOCATES a probable span. is_verified is always False for it.
    is_approximate: bool = False
    approximate_similarity: Optional[float] = None
    approximate_text: Optional[str] = None


@dataclass(frozen=True)
class ApproximateMatch:
    """A probable (not exact) location of a quote in page text."""

    start_offset: int
    end_offset: int
    similarity: float
    matched_text: str


def normalize_whitespace_for_matching(text: str) -> str:
    """Normalize whitespace and Unicode NFC for resilient quote matching."""
    if not text:
        return ""
    normalized = unicodedata.normalize("NFC", text)
    return " ".join(normalized.split())


def _build_zero_width_resilient_pattern(text: str) -> Optional[str]:
    """
    Builds a regex pattern allowing optional zero-width formatting codepoints
    (ZWNJ \\u200c, ZWSP \\u200b, BOM \\ufeff) between characters and whitespace.
    Crucially preserves meaningful Sinhala characters such as ZWJ (\\u200d)
    which forms conjunct consonants (e.g. repaya, yansaya, rakaransaya).
    """
    if not text:
        return None
    tokens = text.split()
    token_pats = []
    for t in tokens:
        # Strip only invisible formatting codepoints, NEVER strip \\u200d (meaningful Sinhala ZWJ)
        cleaned = re.sub(r"[\u200b\u200c\ufeff]", "", t)
        if cleaned:
            token_pats.append(r"[\u200b\u200c\ufeff]*".join(re.escape(c) for c in cleaned))
    if not token_pats:
        return None
    return r"[\s\u200b\u200c\ufeff]+".join(token_pats)


def find_quote_offsets(
    page_text: str,
    quote: str,
) -> Tuple[Optional[int], Optional[int], bool]:
    """
    Find exact start and end character offsets of a quote within the page text.
    First attempts exact literal match, then normalized whitespace match.
    
    Returns:
        (start_offset, end_offset, is_match)
    """
    if not page_text or not quote:
        return None, None, False

    norm_page = unicodedata.normalize("NFC", page_text)
    norm_quote = unicodedata.normalize("NFC", quote.strip())

    if not norm_quote:
        return None, None, False

    # 1. Exact substring match
    idx = norm_page.find(norm_quote)
    if idx != -1:
        return idx, idx + len(norm_quote), True

    # 2. Case-insensitive substring match
    idx_lower = norm_page.lower().find(norm_quote.lower())
    if idx_lower != -1:
        return idx_lower, idx_lower + len(norm_quote), True

    # 3. Flexible whitespace regex match
    escaped_tokens = [re.escape(t) for t in norm_quote.split()]
    if escaped_tokens:
        pattern = r"\s+".join(escaped_tokens)
        match = re.search(pattern, norm_page, flags=re.IGNORECASE)
        if match:
            return match.start(), match.end(), True

    # 4. Zero-width character resilient matching directly in norm_page
    # Ensures offsets match original text exactly without index shift,
    # and strictly preserves meaningful Sinhala characters like ZWJ (\u200d)
    zw_pattern = _build_zero_width_resilient_pattern(norm_quote)
    if zw_pattern:
        zw_match = re.search(zw_pattern, norm_page, flags=re.IGNORECASE)
        if zw_match:
            return zw_match.start(), zw_match.end(), True

    # 5. Quote-trimmed matching (strips surrounding quotation marks or trailing punctuation from cited quote)
    stripped_q = re.sub(r"^[\"\'“‘\(\[\s]+|[\"\'”’\)\]\.\,\:\;\s]+$", "", norm_quote)
    if stripped_q and stripped_q != norm_quote:
        idx_sq = norm_page.find(stripped_q)
        if idx_sq != -1:
            return idx_sq, idx_sq + len(stripped_q), True
        sq_tokens = [re.escape(t) for t in stripped_q.split()]
        if sq_tokens:
            sq_pattern = r"\s+".join(sq_tokens)
            sq_match = re.search(sq_pattern, norm_page, flags=re.IGNORECASE)
            if sq_match:
                return sq_match.start(), sq_match.end(), True
        zw_sq_pattern = _build_zero_width_resilient_pattern(stripped_q)
        if zw_sq_pattern:
            zw_sq_match = re.search(zw_sq_pattern, norm_page, flags=re.IGNORECASE)
            if zw_sq_match:
                return zw_sq_match.start(), zw_sq_match.end(), True

    return None, None, False


_INVISIBLE = re.compile(r"[\u200b\u200c\ufeff]")


def _fold(text: str) -> str:
    """Comparison form for approximate matching: NFC, invisible formatting removed (meaningful ZWJ kept), case-folded."""
    return _INVISIBLE.sub("", unicodedata.normalize("NFC", text)).casefold()


def _digit_groups(text: str) -> List[str]:
    """Digit runs as ASCII strings, so 5,000,000 and 6,000,000 can never be treated as the same quote."""
    groups = []
    for run in re.findall(r"\d+", text):
        groups.append("".join(str(unicodedata.decimal(ch, 0)) for ch in run))
    return groups


def find_approximate_offsets(
    page_text: str,
    quote: str,
    *,
    min_similarity: float = 0.90,
    min_chars: int = 12,
) -> Optional[ApproximateMatch]:
    """
    Locate the page span most similar to a quote that could not be found exactly (typically OCR noise inside the quote).

    Deliberately strict, because a wrong location is worse than none:
    - the quote must be at least min_chars long after normalisation (short quotes are too easy to match by chance);
    - similarity must reach min_similarity (difflib ratio over whole-token windows);
    - every number in the quote must appear, unchanged, in the matched span (an OCR slip in an amount or an area changes meaning).
    Returns None when nothing qualifies. It never raises on empty input.
    """
    if not page_text or not quote or not quote.strip():
        return None
    norm_page = unicodedata.normalize("NFC", page_text)
    quote_tokens = _fold(quote).split()
    if not quote_tokens:
        return None
    folded_quote = " ".join(quote_tokens)
    if len(folded_quote) < min_chars:
        return None
    quote_digits = sorted(_digit_groups(folded_quote))
    page_tokens = [(m.start(), m.end(), _fold(m.group())) for m in re.finditer(r"\S+", norm_page)]
    n = len(quote_tokens)
    best: Optional[Tuple[float, int, int]] = None
    for size in sorted({max(1, n - 1), n, n + 1}):
        for i in range(0, len(page_tokens) - size + 1):
            window = page_tokens[i:i + size]
            candidate = " ".join(t[2] for t in window)
            matcher = difflib.SequenceMatcher(None, folded_quote, candidate, autojunk=False)
            if matcher.real_quick_ratio() < min_similarity or matcher.quick_ratio() < min_similarity:
                continue
            ratio = matcher.ratio()
            if ratio < min_similarity or (best is not None and ratio <= best[0]):
                continue
            if sorted(_digit_groups(candidate)) != quote_digits:
                continue
            best = (ratio, window[0][0], window[-1][1])
    if best is None:
        return None
    ratio, start, end = best
    return ApproximateMatch(start, end, round(ratio, 4), norm_page[start:end])


def ground_evidence(
    page_texts_by_number: Dict[int, str],
    page_number: int,
    quote: Optional[str],
    *,
    approximate: Optional[bool] = None,
) -> GroundedEvidence:
    """
    Validate whether a model-produced evidence quote actually exists on the cited OCR page.
    Prevents fabricated model evidence from polluting the governance record.
    """
    if page_number not in page_texts_by_number:
        return GroundedEvidence(
            page_number=page_number,
            quote=quote or "",
            start_offset=None,
            end_offset=None,
            is_verified=False,
            warning=f"Page {page_number} does not exist in the document (document has pages {sorted(page_texts_by_number.keys())}).",
        )

    if not quote or not quote.strip():
        return GroundedEvidence(
            page_number=page_number,
            quote="",
            start_offset=None,
            end_offset=None,
            is_verified=False,
            warning=f"Fact on page {page_number} was produced without any supporting quote.",
        )

    clean_page_text = page_texts_by_number[page_number]
    start, end, matched = find_quote_offsets(clean_page_text, quote)

    if matched:
        return GroundedEvidence(
            page_number=page_number,
            quote=quote.strip(),
            start_offset=start,
            end_offset=end,
            is_verified=True,
            warning=None,
        )

    # Check if quote exists on a DIFFERENT page
    other_pages = []
    for p_num, text in page_texts_by_number.items():
        if p_num != page_number:
            _, _, other_matched = find_quote_offsets(text, quote)
            if other_matched:
                other_pages.append(p_num)

    if other_pages:
        warning = (
            f"Quote was not found on cited page {page_number}, but was found on page(s) {other_pages}. "
            "Evidence provenance citation is inaccurate."
        )
    else:
        warning = (
            f"Quote '{quote[:60]}...' was NOT found in the OCR text of page {page_number}. "
            "Evidence citation could not be grounded in source text."
        )

    if approximate is None:
        from app.core.config import settings  # local import: grounding stays importable without service settings
        approximate = settings.grounding_approximate_enabled
    if approximate and not other_pages:
        from app.core.config import settings
        near = find_approximate_offsets(
            clean_page_text, quote,
            min_similarity=settings.grounding_approximate_min_similarity,
            min_chars=settings.grounding_approximate_min_chars,
        )
        if near is not None:
            return GroundedEvidence(
                page_number=page_number,
                quote=quote.strip(),
                start_offset=near.start_offset,
                end_offset=near.end_offset,
                is_verified=False,  # never verified: the officer must compare with the PDF
                warning=(
                    f"APPROXIMATE match ({near.similarity:.0%} similar) on page {page_number}: the quote was not found exactly, "
                    f"but this text is close: '{near.matched_text[:80]}'. Not verified; the officer must confirm against the document."
                ),
                is_approximate=True,
                approximate_similarity=near.similarity,
                approximate_text=near.matched_text,
            )

    return GroundedEvidence(
        page_number=page_number,
        quote=quote.strip(),
        start_offset=None,
        end_offset=None,
        is_verified=False,
        warning=warning,
    )

