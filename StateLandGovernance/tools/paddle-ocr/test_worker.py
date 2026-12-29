"""Real PDF decoding regression tests with inference isolated."""
import io
import unittest
from unittest.mock import patch
from fastapi.testclient import TestClient
from PIL import Image
import app


class WorkerTests(unittest.TestCase):
    def pdf(self, pages):
        image = Image.new("RGB", (200, 100), "white")
        data = io.BytesIO()
        image.save(data, format="PDF", save_all=True, append_images=[image.copy() for _ in range(pages - 1)])
        return data.getvalue()

    def test_two_pdf_pages_render_successfully(self):
        def recognize(images):
            self.assertEqual(len(images), 2)
            self.assertTrue(all(item.width > 0 for item in images))
            return {"text": "test", "pages": [1, 2], "tables": []}
        with patch.object(app, "read_images", side_effect=recognize):
            result = TestClient(app.app).post("/extract", files={"file": ("test.pdf", self.pdf(2))})
        self.assertEqual(result.status_code, 200)
        self.assertEqual(result.json()["pages"], [1, 2])

    def test_more_than_two_pages_are_rejected(self):
        result = TestClient(app.app).post("/extract", files={"file": ("test.pdf", self.pdf(3))})
        self.assertEqual(result.status_code, 400)

    def test_invalid_document_returns_controlled_error(self):
        result = TestClient(app.app).post("/extract", files={"file": ("invalid", b"invalid")})
        self.assertEqual(result.status_code, 503)


if __name__ == "__main__":
    unittest.main()
