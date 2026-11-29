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

    def test_rejects_network_required_model(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["network_required_at_runtime"] = True
        self.assertTrue(any("network at runtime" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_malformed_checksum(self):
        data = copy.deepcopy(self.manifest)
        data["models"][0]["sha256"] = "not-a-checksum"
        self.assertTrue(any("sha256" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_inconsistent_storage_total(self):
        data = copy.deepcopy(self.manifest)
        data["storage_budget"]["estimated_model_weights_total_mb"] += 1
        self.assertTrue(any("does not match model sum" in e for e in VALIDATOR.validate_manifest(data)))

    def test_rejects_unknown_default_model(self):
        data = copy.deepcopy(self.manifest)
        data["default_model"] = "missing-model"
        self.assertTrue(any("default_model" in e for e in VALIDATOR.validate_manifest(data)))


if __name__ == "__main__":
    unittest.main()
