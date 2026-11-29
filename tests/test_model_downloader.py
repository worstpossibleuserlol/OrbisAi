import hashlib
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location(
    "download_models", ROOT / "tools" / "download-models.py"
)
DOWNLOADER = importlib.util.module_from_spec(SPEC)
assert SPEC.loader is not None
SPEC.loader.exec_module(DOWNLOADER)


class ModelDownloaderTests(unittest.TestCase):
    def setUp(self):
        self.payload = b"pinned fake GGUF payload for downloader tests"
        self.model = {
            "id": "orbis-test",
            "gguf_repository": "example/model-GGUF",
            "source_revision": "0123456789abcdef0123456789abcdef01234567",
            "filename": "test-model-Q4_K_M.gguf",
            "install_path": "models/test/test-model-Q4_K_M.gguf",
            "size_bytes": len(self.payload),
            "sha256": hashlib.sha256(self.payload).hexdigest(),
        }

    def test_load_models_rejects_non_object_manifest_root(self):
        with tempfile.TemporaryDirectory() as folder:
            manifest = Path(folder) / "manifest.json"
            manifest.write_text(json.dumps([]), encoding="utf-8")
            with self.assertRaises(ValueError):
                DOWNLOADER.load_models(manifest)

    def test_load_models_rejects_unsafe_manifest_entry(self):
        with tempfile.TemporaryDirectory() as folder:
            manifest = Path(folder) / "manifest.json"
            invalid_model = dict(self.model)
            invalid_model["id"] = "../escape"
            manifest.write_text(json.dumps({"models": [invalid_model]}), encoding="utf-8")
            with self.assertRaises(ValueError):
                DOWNLOADER.load_models(manifest)

    def test_rejects_unsafe_install_path_before_any_download(self):
        invalid_paths = (
            "../outside/test-model.gguf",
            "models/../../outside/test-model.gguf",
            r"models\\test\\test-model-Q4_K_M.gguf",
            "/tmp/test-model.gguf",
            "models/test/../test-model-Q4_K_M.gguf",
            "models/./test/test-model-Q4_K_M.gguf",
            "models//test/test-model-Q4_K_M.gguf",
        )
        for install_path in invalid_paths:
            model = dict(self.model)
            model["install_path"] = install_path
            with self.subTest(install_path=install_path):
                with self.assertRaises(ValueError):
                    DOWNLOADER.build_download_url(model)

    def test_builds_revision_pinned_download_url(self):
        url = DOWNLOADER.build_download_url(self.model)
        self.assertIn(self.model["gguf_repository"], url)
        self.assertIn(self.model["source_revision"], url)
        self.assertIn(self.model["filename"], url)
        self.assertIn("?download=true", url)

    def test_verifies_exact_size_and_sha256(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / self.model["filename"]
            path.write_bytes(self.payload)
            self.assertTrue(DOWNLOADER.verify_model_file(self.model, path))
            path.write_bytes(self.payload + b"extra")
            self.assertFalse(DOWNLOADER.verify_model_file(self.model, path))

    def test_rejects_model_id_path_traversal_before_creating_directories(self):
        model = dict(self.model)
        model["id"] = "../../outside"
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with self.assertRaises(ValueError):
                DOWNLOADER.download_model(model, root)
            self.assertEqual([], list(root.iterdir()))

    def test_rejects_filename_path_traversal_before_creating_directories(self):
        model = dict(self.model)
        model["filename"] = "../outside.gguf"
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with self.assertRaises(ValueError):
                DOWNLOADER.download_model(model, root)
            self.assertEqual([], list(root.iterdir()))

    def test_rejects_backslash_filename_traversal(self):
        model = dict(self.model)
        model["filename"] = "..\\\\outside.gguf"
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with self.assertRaises(ValueError):
                DOWNLOADER.download_model(model, root)
            self.assertEqual([], list(root.iterdir()))

    def test_rejects_dot_segment_repository(self):
        model = dict(self.model)
        model["gguf_repository"] = "../model"
        with self.assertRaises(ValueError):
            DOWNLOADER.build_download_url(model)

    def test_rejects_unpinned_revision_and_invalid_artifact_metadata(self):
        invalid_models = []
        model = dict(self.model)
        model["source_revision"] = "main"
        invalid_models.append(model)
        model = dict(self.model)
        model["size_bytes"] = True
        invalid_models.append(model)
        model = dict(self.model)
        model["sha256"] = "not-a-digest"
        invalid_models.append(model)

        for invalid in invalid_models:
            with self.subTest(model=invalid):
                with self.assertRaises(ValueError):
                    DOWNLOADER.build_download_url(invalid)

    def test_verification_returns_false_for_invalid_manifest_entry(self):
        model = dict(self.model)
        model["id"] = "../escape"
        with tempfile.TemporaryDirectory() as folder:
            self.assertFalse(DOWNLOADER.verify_model_file(model, Path(folder) / "missing.gguf"))

    def test_download_promotes_only_verified_file(self):
        class FakeResponse:
            def __init__(self, payload):
                self.payload = payload
                self.position = 0
                self.headers = {"Content-Length": str(len(payload))}

            def __enter__(self):
                return self

            def __exit__(self, exc_type, exc, tb):
                return False

            def read(self, size):
                chunk = self.payload[self.position:self.position + size]
                self.position += len(chunk)
                return chunk

        def fake_urlopen(request, timeout):
            self.assertEqual(45, timeout)
            self.assertIn(self.model["source_revision"], request.full_url)
            return FakeResponse(self.payload)

        with tempfile.TemporaryDirectory() as folder:
            path = DOWNLOADER.download_model(
                self.model, Path(folder), timeout=45, urlopen_fn=fake_urlopen
            )
            self.assertTrue(DOWNLOADER.verify_model_file(self.model, path))
            self.assertFalse(path.with_name(path.name + ".partial").exists())

    def test_failed_post_promotion_verification_removes_only_bad_new_file(self):
        from unittest.mock import patch

        class FakeResponse:
            def __init__(self, payload):
                self.payload = payload
                self.position = 0
                self.headers = {"Content-Length": str(len(payload))}

            def __enter__(self):
                return self

            def __exit__(self, exc_type, exc, tb):
                return False

            def read(self, size):
                chunk = self.payload[self.position:self.position + size]
                self.position += len(chunk)
                return chunk

        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with patch.object(DOWNLOADER, "verify_model_file", side_effect=[False, False, False]):
                with self.assertRaises(IOError):
                    DOWNLOADER.download_model(
                        self.model, root,
                        urlopen_fn=lambda request, timeout: FakeResponse(self.payload),
                    )
            destination = root / self.model["id"] / self.model["filename"]
            self.assertFalse(destination.exists())
            self.assertEqual([], list(root.rglob("*.partial")))

    def test_download_rejects_wrong_sha_and_removes_partial(self):
        class FakeResponse:
            headers = {}

            def __enter__(self):
                return self

            def __exit__(self, exc_type, exc, tb):
                return False

            def read(self, size):
                if hasattr(self, "sent"):
                    return b""
                self.sent = True
                return self.payload

            def __init__(self, payload):
                self.payload = payload

        model = dict(self.model)
        model["sha256"] = "0" * 64
        with tempfile.TemporaryDirectory() as folder:
            with self.assertRaises(ValueError):
                DOWNLOADER.download_model(
                    model, Path(folder),
                    urlopen_fn=lambda request, timeout: FakeResponse(self.payload),
                )
            partials = list(Path(folder).rglob("*.partial"))
            self.assertEqual([], partials)


if __name__ == "__main__":
    unittest.main()
