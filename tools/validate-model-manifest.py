#!/usr/bin/env python3
"""Validate OrbisAI's versioned offline model catalog."""

from __future__ import annotations

import json
import pathlib
import re
import sys
from typing import Any


def validate_manifest(data: Any) -> list[str]:
    errors: list[str] = []
    if not isinstance(data, dict):
        return ["manifest root must be an object"]
    if data.get("schema_version") != 2:
        errors.append("expected schema_version 2")

    models = data.get("models")
    if not isinstance(models, list) or not models:
        return errors + ["models must be a non-empty array"]

    ids: set[str] = set()
    names: set[str] = set()
    paths: set[str] = set()
    total_size = 0
    required_strings = (
        "id", "display_name", "base_model", "gguf_repository", "model_card",
        "license_source", "filename", "install_path", "license", "quantization",
        "prompt_template_source", "status", "source_revision", "sha256",
    )

    for index, model in enumerate(models):
        where = f"models[{index}]"
        if not isinstance(model, dict):
            errors.append(f"{where} must be an object")
            continue

        for key in required_strings:
            if not isinstance(model.get(key), str) or not model[key].strip():
                errors.append(f"{where}.{key} must be a non-empty string")

        model_id = model.get("id")
        if isinstance(model_id, str) and model_id:
            if not re.fullmatch(r"[a-z0-9]+(?:-[a-z0-9]+)*", model_id):
                errors.append(f"{where}.id must contain only lowercase letters, digits and single hyphens")
            if model_id in ids:
                errors.append(f"duplicate model id: {model_id}")
            ids.add(model_id)

        repository = model.get("gguf_repository")
        if isinstance(repository, str):
            repository_parts = repository.split("/")
            if (not re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+", repository) or
                    any(part in (".", "..") for part in repository_parts)):
                errors.append(f"{where}.gguf_repository must use safe owner/repository format")

        display_name = model.get("display_name")
        if isinstance(display_name, str) and display_name:
            if display_name in names:
                errors.append(f"duplicate display name: {display_name}")
            names.add(display_name)

        path_value = model.get("install_path")
        if isinstance(path_value, str) and path_value:
            model_path = pathlib.PurePosixPath(path_value)
            path_segments = path_value.split("/")
            if (model_path.is_absolute() or
                    any(segment in ("", ".", "..") for segment in path_segments) or
                    model_path.parts[:1] != ("models",) or
                    "\\" in path_value or ":" in path_value or
                    any(ord(character) < 32 for character in path_value) or path_value.startswith("//")):
                errors.append(f"{where}.install_path must be a safe relative path")
            if path_value in paths:
                errors.append(f"duplicate install_path: {path_value}")
            paths.add(path_value)
            filename = model.get("filename")
            if isinstance(filename, str) and filename and model_path.name != filename:
                errors.append(f"{where}.install_path filename must match filename")

        filename = model.get("filename")
        if isinstance(filename, str) and (
            not filename.endswith(".gguf") or filename in (".gguf", ".", "..") or
            "/" in filename or "\\" in filename or ":" in filename or
            any(ord(character) < 32 for character in filename) or
            pathlib.PurePosixPath(filename).name != filename
        ):
            errors.append(f"{where}.filename must be a plain .gguf filename without path separators")

        if model.get("format") != "gguf":
            errors.append(f"{where}.format must be gguf")
        if model.get("prompt_template_source") != "gguf-metadata":
            errors.append(f"{where}.prompt_template_source must be gguf-metadata")
        if model.get("network_required_at_runtime") is not False:
            errors.append(f"{where} must not require network at runtime")

        quantization = model.get("quantization")
        expected_file_type = {"Q4_K_M": 15}.get(quantization) if isinstance(quantization, str) else None
        gguf_file_type = model.get("gguf_file_type")
        if not isinstance(gguf_file_type, int) or isinstance(gguf_file_type, bool):
            errors.append(f"{where}.gguf_file_type must be an integer")
        elif expected_file_type is None or gguf_file_type != expected_file_type:
            errors.append(f"{where}.gguf_file_type does not match quantization")

        parameter_count = model.get("parameter_count")
        if not isinstance(parameter_count, int) or isinstance(parameter_count, bool) or parameter_count <= 0:
            errors.append(f"{where}.parameter_count must be a positive integer")

        size_mb = model.get("approximate_size_mb")
        if not isinstance(size_mb, int) or isinstance(size_mb, bool) or size_mb <= 0:
            errors.append(f"{where}.approximate_size_mb must be a positive integer")
        else:
            total_size += size_mb

        source_revision = model.get("source_revision")
        if not isinstance(source_revision, str) or not re.fullmatch(r"[0-9a-fA-F]{40}", source_revision):
            errors.append(f"{where}.source_revision must be a full 40-character immutable commit SHA")

        checksum = model.get("sha256")
        if not isinstance(checksum, str) or not re.fullmatch(r"[0-9a-fA-F]{64}", checksum):
            errors.append(f"{where}.sha256 must be a pinned 64-character SHA-256 digest")

        file_size = model.get("size_bytes")
        if not isinstance(file_size, int) or isinstance(file_size, bool) or file_size <= 0:
            errors.append(f"{where}.size_bytes must be a positive integer")
        if model.get("status") != "source-pinned":
            errors.append(f"{where}.status must be source-pinned before a model can be imported")

        if not isinstance(model.get("included_in_repository"), bool):
            errors.append(f"{where}.included_in_repository must be a boolean")

    default_model = data.get("default_model")
    if not isinstance(default_model, str) or default_model not in ids:
        errors.append("default_model must identify one listed model")

    budget = data.get("storage_budget")
    if not isinstance(budget, dict):
        errors.append("storage_budget must be an object")
    else:
        declared_total = budget.get("estimated_model_weights_total_mb")
        if declared_total != total_size:
            errors.append(
                f"storage_budget estimated total ({declared_total}) does not match model sum ({total_size})"
            )
        low = budget.get("target_installed_total_min_mb")
        high = budget.get("target_installed_total_max_mb")
        integer_values = (low, high)
        if any(not isinstance(value, int) or isinstance(value, bool) for value in integer_values) or low <= 0 or high < low:
            errors.append("storage_budget target range is invalid")

    return errors


def main() -> int:
    root = pathlib.Path(__file__).resolve().parents[1]
    manifest_path = root / "models" / "manifest.json"
    try:
        data = json.loads(manifest_path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as exc:
        print(f"manifest error: {exc}", file=sys.stderr)
        return 1

    errors = validate_manifest(data)
    if errors:
        for error in errors:
            print(f"manifest error: {error}", file=sys.stderr)
        return 1

    count = len(data["models"])
    print(f"validated {count} OrbisAI model entries; estimated weights: "
          f"{data['storage_budget']['estimated_model_weights_total_mb']} MB")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
