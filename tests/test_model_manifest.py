import copy
import importlib.util
import json
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location(
    "validate_model_manifest", ROOT / "tools" / "validate-model-manifest.py"
)
VALIDATOR = importlib.util.module_from_spec(SPEC)
assert SPEC.loader is not None
SPEC.loader.exec_module(VALIDATOR)


class ModelManifestTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.manifest = json.loads((ROOT / "models" / "manifest.json").read_text(encoding="utf-8"))

    def test_checked_in_manifest_is_valid(self):
        self.assertEqual([], VALIDATOR.validate_manifest(self.manifest))

    def test_requires_three_named_model_candidates(self):
        ids = {item["id"] for item in self.manifest["models"]}
        names = {item["display_name"] for item in self.manifest["models"]}
        self.assertEqual({"orbis-nano", "orbis-lite", "orbis-plus"}, ids)
        self.assertEqual({"Orbis Nano", "Orbis Lite", "Orbis Plus"}, names)

    def test_rejects_duplicate_ids(self):
        data = copy.deepcopy(self.manifest)
        data["models"][1]["id"] = data["models"][0]["id"]
        self.assertTrue(any("duplicate model id" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_path_traversal(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["install_path"] = "models/../../private.gguf"
        self.assertTrue(any("safe relative path" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_windows_install_path_traversal(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["install_path"] = r"models\\..\\..\\private.gguf"
        self.assertTrue(any("safe relative path" in e for e in VALIDATOR.validate_manifest(data)))

    def test_requires_model_install_path_under_models_directory(self):
        data = copy.deepcopy(self.manifest)
        filename = data["models"][0]["filename"]
        data["models"][0]["install_path"] = "downloads/nano/" + filename
        self.assertTrue(any("safe relative path" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_dot_and_empty_install_path_segments(self):
        for install_path in (
            "models/./nano/SmolLM2-360M-Instruct-Q4_K_M.gguf",
            "models//nano/SmolLM2-360M-Instruct-Q4_K_M.gguf",
            "models/nano//SmolLM2-360M-Instruct-Q4_K_M.gguf",
        ):
            data = copy.deepcopy(self.manifest)
            data["models"][0]["install_path"] = install_path
            with self.subTest(install_path=install_path):
                self.assertTrue(any("safe relative path" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_windows_filename_traversal(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["filename"] = r"..\\private.gguf"
        data["models"][0]["install_path"] = "models/nano/" + data["models"][0]["filename"]
        self.assertTrue(any("plain .gguf filename" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_unsafe_model_identifier(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["id"] = "../orbis-nano"
        self.assertTrue(any(".id must contain" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_malformed_repository_path(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["gguf_repository"] = "../../private/model"
        self.assertTrue(any("owner/repository format" in e for e in VALIDATOR.validate_manifest(data)))

    def test_non_string_quantization_returns_validation_error(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["quantization"] = []
        errors = VALIDATOR.validate_manifest(data)
        self.assertTrue(any("gguf_file_type" in e for e in errors))

    def test_unhashable_default_model_returns_validation_error(self):
        data = copy.deepcopy(self.manifest)
        data["default_model"] = ["orbis-nano"]
        errors = VALIDATOR.validate_manifest(data)
        self.assertTrue(any("default_model" in e for e in errors))

    def test_rejects_dot_segment_repository(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["gguf_repository"] = "../model"
        self.assertTrue(any("safe owner/repository" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_drive_prefixed_install_path(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["install_path"] = "C:/outside/model.gguf"
        self.assertTrue(any("safe relative path" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_control_characters_in_filename(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["filename"] = "bad\nname.gguf"
        data["models"][0]["install_path"] = "models/nano/" + data["models"][0]["filename"]
        self.assertTrue(any("plain .gguf filename" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_install_path_filename_mismatch(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["install_path"] = "models/nano/another-name.gguf"
        self.assertTrue(any("filename must match" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_non_boolean_repository_flag(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["included_in_repository"] = 0
        self.assertTrue(any("must be a boolean" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_network_required_model(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["network_required_at_runtime"] = True
        self.assertTrue(any("network at runtime" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_malformed_checksum(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["sha256"] = "not-a-checksum"
        self.assertTrue(any("sha256" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_mismatched_quantization_file_type(self):
        data = copy.deepcopy(self.manifest)
        data["models"][1]["gguf_file_type"] = 17
        self.assertTrue(any("gguf_file_type" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_inconsistent_storage_total(self):
        data = copy.deepcopy(self.manifest)
        data["storage_budget"]["estimated_model_weights_total_mb"] += 1
        self.assertTrue(any("does not match model sum" in e for e in VALIDATOR.validate_manifest(data)))


    def test_rejects_missing_source_revision(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["source_revision"] = None
        self.assertTrue(any("source_revision" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_short_revision(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["source_revision"] = "abcdef1234567"
        self.assertTrue(any("40-character" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_missing_model_sha256(self):
        data = copy.deepcopy(self.manifest)
        data["models"][1]["sha256"] = None
        self.assertTrue(any("sha256" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_invalid_exact_file_size(self):
        data = copy.deepcopy(self.manifest)
        data["models"][2]["size_bytes"] = 0
        self.assertTrue(any("size_bytes" in e for e in VALIDATOR.validate_manifest(data)))

    def test_catalog_pins_three_distinct_sources(self):
        repositories = {item["gguf_repository"] for item in self.manifest["models"]}
        revisions = {item["source_revision"] for item in self.manifest["models"]}
        hashes = {item["sha256"] for item in self.manifest["models"]}
        self.assertEqual(3, len(repositories))
        self.assertEqual(3, len(revisions))
        self.assertEqual(3, len(hashes))
        self.assertTrue(all(item["status"] == "source-pinned" for item in self.manifest["models"]))

    def test_qwen3_uses_balanced_recommended_quantization(self):
        lite = next(item for item in self.manifest["models"] if item["id"] == "orbis-lite")
        self.assertEqual("Q4_K_M", lite["quantization"])
        self.assertEqual("Qwen_Qwen3-0.6B-Q4_K_M.gguf", lite["filename"])
        self.assertEqual("models/lite/Qwen_Qwen3-0.6B-Q4_K_M.gguf", lite["install_path"])

    def test_all_model_weights_are_external(self):
        self.assertTrue(all(not item["included_in_repository"] for item in self.manifest["models"]))

    def test_rejects_unknown_default_model(self):
        data = copy.deepcopy(self.manifest)
        data["default_model"] = "missing-model"
        self.assertTrue(any("default_model" in e for e in VALIDATOR.validate_manifest(data)))


if __name__ == "__main__":
    unittest.main()
