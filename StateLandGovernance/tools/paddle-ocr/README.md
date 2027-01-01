# Component 2 local PaddleOCR worker

The Documents and Document Processing screens provide Microsoft / PaddleOCR buttons. Preview the original PDF/image to check its language, then choose a provider and extract. This choice applies to all selected documents. Switching providers preserves the files but clears extracted evidence, financial fields, confirmation, assessment and proposal, allowing a fresh extraction. Results include the provider used. No automatic fallback occurs.

Microsoft remains the default for Sinhala / English or mixed-language evidence. This Paddle integration explicitly uses the `en_PP-OCRv5_mobile_rec` English recognition model with `PP-OCRv5_mobile_det` detection, two CPU threads and MKL-DNN disabled. It returns real recognized text and page coverage, but no structured tables. The existing field mapper can read explicit text labels; missing financial values require manual verification against the original document. Financial arithmetic and assessment rules are unchanged.

## Start locally

Use Python 3.10–3.12 with a supported PaddlePaddle CPU wheel. From this directory:

```sh
python3.12 -m venv .venv
.venv/bin/python -m pip install -r requirements.txt
.venv/bin/python -m uvicorn app:app --host 127.0.0.1 --port 8091
```

The first extraction downloads Paddle's public models and may take several minutes. Model files are cached by Paddle; uploaded document bytes and rendered pages are processed in memory, without saving the document. `/health` reports whether the model has loaded; it does not claim extraction accuracy.

The .NET API defaults to `http://127.0.0.1:8091/extract`. Override with server environment variable `PaddleOcr__Endpoint` (the full extraction URL) when needed. Restart the API after changing configuration. Keep the worker on loopback; it has no public authentication. For container deployments use a private service network and configure the API endpoint accordingly.

The API validates uploads and sends ordered batches of at most two pages / 4 MB to either provider. The worker renders PDFs at 144 DPI and rejects excessive image dimensions. Existing incomplete-evidence rules apply to both providers. If the worker is stopped, Paddle extraction reports an error; it never sends the document to Microsoft instead.

Official API/install references: https://www.paddleocr.ai/latest/en/quick_start.html and https://www.paddleocr.ai/latest/en/version3.x/installation.html.
