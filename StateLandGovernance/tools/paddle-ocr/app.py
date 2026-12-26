"""Local English OCR worker. Bind to loopback; documents are never persisted."""
import io
import threading

from fastapi import FastAPI, File, HTTPException, UploadFile
from PIL import Image
import numpy as np
import pypdfium2 as pdfium
from paddleocr import PaddleOCR

app = FastAPI(title="Financial English PaddleOCR")
_lock = threading.Lock()
_engine = None


def read_images(images):
    global _engine
    # Paddle inference is serialized and the model is reused across requests.
    with _lock:
        if _engine is None:
            _engine = PaddleOCR(text_detection_model_name="PP-OCRv5_mobile_det",
                                text_recognition_model_name="en_PP-OCRv5_mobile_rec",
                                cpu_threads=2, enable_mkldnn=False, use_doc_orientation_classify=False,
                                use_doc_unwarping=False, use_textline_orientation=False)
        texts = []
        for image in images:
            # Paddle's ndarray interface expects BGR.
            results = list(_engine.predict(np.asarray(image.convert("RGB"))[:, :, ::-1].copy()))
            if len(results) != 1:
                raise RuntimeError("Unexpected OCR page count")
            texts.append("\n".join(results[0]["rec_texts"]))
        return {"text": "\n\n".join(texts), "pages": list(range(1, len(texts) + 1)), "tables": []}


@app.get("/health")
def health():
    return {"provider": "paddle", "language": "en", "modelLoaded": _engine is not None}


@app.post("/extract")
def extract(file: UploadFile = File(...)):
    data = file.file.read(4 * 1024 * 1024 + 1)
    if not data or len(data) > 4 * 1024 * 1024:
        raise HTTPException(400, "Choose a non-empty batch no larger than 4 MB")
    images = []
    try:
        if data.startswith(b"%PDF-"):
            document = pdfium.PdfDocument(data)
            try:
                if not 1 <= len(document) <= 2:
                    raise HTTPException(400, "Send one or two PDF pages per batch")
                for index in range(len(document)):
                    page = document[index]
                    try:
                        if page.get_width() * page.get_height() * 4 > 40_000_000:
                            raise HTTPException(400, "PDF page dimensions exceed the rendering limit")
                        bitmap = page.render(scale=2)
                        try:
                            images.append(bitmap.to_pil().copy())
                        finally:
                            bitmap.close()
                    finally:
                        page.close()
            finally:
                document.close()
        else:
            with Image.open(io.BytesIO(data)) as image:
                if image.format not in ("PNG", "JPEG") or image.width * image.height > 40_000_000:
                    raise HTTPException(400, "Choose a PNG/JPEG within the image dimension limit")
                images.append(image.convert("RGB"))
        return read_images(images)
    except HTTPException:
        raise
    except Exception:
        # Never expose document content, paths or model internals in API errors.
        raise HTTPException(503, "PaddleOCR could not read this batch; check worker installation and model availability") from None
    finally:
        for image in images:
            image.close()
