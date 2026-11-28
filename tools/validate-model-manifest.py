#!/usr/bin/env python3
"""Validate OrbisAI's offline model manifest without downloading model files."""

from __future__ import annotations

import json
import pathlib
import sys


def main() -> int:
    root = pathlib.Path(__file__).resolve().parents[1]
    manifest_path = root / "models" / "manifest.json"

    try:
        data = json.loads(manifest_path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as exc:
        print(f"manifest error: {exc}", file=sys.stderr)
        return 1

    models = data.get("models")
    if data.get("schema_version") != 1 or not isinstance(models, list) or not models:
        print("manifest error: expected schema_version 1 and a non-empty models list", file=sys.stderr)
        return 1

    ids = set()
    for model in models:
        required = ("id", "filename", "install_path", "format", "source_repository", "license")
        if not isinstance(model, dict) or any(not model.get(key) for key in required):
            print("manifest error: model entry is missing a required field", file=sys.stderr)
            return 1
        if model["id"] in ids:
            print(f"manifest error: duplicate model id {model['id']}", file=sys.stderr)
            return 1
        ids.add(model["id"])
        install_path = pathlib.PurePosixPath(model["install_path"])
        if install_path.is_absolute() or ".." in install_path.parts:
            print(f"manifest error: unsafe install_path for {model['id']}", file=sys.stderr)
            return 1
        if model["format"].lower() != "gguf":
            print(f"manifest error: unsupported format for {model['id']}", file=sys.stderr)
            return 1
        if model.get("network_required_at_runtime") is not False:
            print(f"manifest error: {model['id']} must not require network at runtime", file=sys.stderr)
            return 1
        if not isinstance(model.get("approximate_size_mb"), int) or model["approximate_size_mb"] <= 0:
            print(f"manifest error: invalid approximate_size_mb for {model['id']}", file=sys.stderr)
            return 1

    if data.get("default_model") not in ids:
        print("manifest error: default_model does not name a listed model", file=sys.stderr)
        return 1

    print(f"validated {len(models)} offline model manifest entry/entries")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
