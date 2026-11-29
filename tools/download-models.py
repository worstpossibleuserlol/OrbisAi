#!/usr/bin/env python3
"""Download and verify the exact GGUF artifacts pinned by OrbisAI's model manifest.

This tool is for a connected development computer. OrbisAI itself stays offline
and imports the verified files from user-provided local storage.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
from pathlib import Path, PurePosixPath
import sys
from typing import Callable
from urllib.parse import quote
from urllib.request import Request, urlopen


ROOT = Path(__file__).resolve().parents[1]
MANIFEST_PATH = ROOT / "models" / "manifest.json"
USER_AGENT = "OrbisAI-model-downloader/2.0"
CHUNK_BYTES = 4 * 1024 * 1024
MODEL_ID_PATTERN = re.compile(r"^[a-z0-9]+(?:-[a-z0-9]+)*$")
REPOSITORY_PATTERN = re.compile(r"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")
REVISION_PATTERN = re.compile(r"^[0-9a-fA-F]{40}$")
SHA256_PATTERN = re.compile(r"^[0-9a-fA-F]{64}$")


def validate_model_entry(model: dict) -> None:
    """Reject malformed manifest entries before they can affect filesystem paths."""
    if not isinstance(model, dict):
        raise ValueError("A model manifest entry must be an object.")

    model_id = model.get("id")
    if not isinstance(model_id, str) or not MODEL_ID_PATTERN.fullmatch(model_id):
        raise ValueError("Model id must contain only lowercase letters, digits and single hyphens.")

    filename = model.get("filename")
    if (not isinstance(filename, str) or not filename.endswith(".gguf") or
            filename in (".gguf", ".", "..") or "/" in filename or "\\" in filename or
            ":" in filename or any(ord(character) < 32 for character in filename) or
            Path(filename).name != filename):
        raise ValueError("Model filename must be a plain .gguf filename without path separators.")

    install_path = model.get("install_path")
    if not isinstance(install_path, str) or not install_path:
        raise ValueError("Model install_path must be a safe relative path.")
    install = PurePosixPath(install_path)
    install_segments = install_path.split("/")
    if (install.is_absolute() or
            any(segment in ("", ".", "..") for segment in install_segments) or
            "\\" in install_path or ":" in install_path or
            any(ord(character) < 32 for character in install_path) or
            install.name != filename or install.parts[:1] != ("models",)):
        raise ValueError("Model install_path must stay under models/ and end with its plain filename.")

    repository = model.get("gguf_repository")
    repository_parts = repository.split("/") if isinstance(repository, str) else []
    if (not isinstance(repository, str) or not REPOSITORY_PATTERN.fullmatch(repository) or
            any(part in (".", "..") for part in repository_parts)):
        raise ValueError("Model repository must use safe owner/repository segments.")

    revision = model.get("source_revision")
    if not isinstance(revision, str) or not REVISION_PATTERN.fullmatch(revision):
        raise ValueError("Model source revision must be a full 40-character commit SHA.")

    expected_size = model.get("size_bytes")
    if not isinstance(expected_size, int) or isinstance(expected_size, bool) or expected_size <= 0:
        raise ValueError("Model size_bytes must be a positive integer.")

    expected_sha = model.get("sha256")
    if not isinstance(expected_sha, str) or not SHA256_PATTERN.fullmatch(expected_sha):
        raise ValueError("Model SHA-256 must be a 64-character hexadecimal digest.")


def load_models(manifest_path: Path = MANIFEST_PATH) -> list[dict]:
    data = json.loads(manifest_path.read_text(encoding="utf-8"))
    if not isinstance(data, dict):
        raise ValueError("The model manifest root must be an object.")
    models = data.get("models")
    if not isinstance(models, list) or not models:
        raise ValueError("The model manifest does not contain a model list.")
    for model in models:
        validate_model_entry(model)
    return models


def build_download_url(model: dict) -> str:
    validate_model_entry(model)
    repo = model["gguf_repository"]
    revision = model["source_revision"]
    filename = quote(model["filename"], safe="")
    return "https://huggingface.co/{}/resolve/{}/{}?download=true".format(
        repo, revision, filename
    )


def calculate_sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        while True:
            chunk = stream.read(CHUNK_BYTES)
            if not chunk:
                break
            digest.update(chunk)
    return digest.hexdigest()


def verify_model_file(model: dict, path: Path) -> bool:
    try:
        validate_model_entry(model)
        if path.stat().st_size != model["size_bytes"]:
            return False
        return calculate_sha256(path).lower() == model["sha256"].lower()
    except (OSError, KeyError, TypeError, ValueError):
        return False


def download_model(
    model: dict,
    output_dir: Path,
    overwrite: bool = False,
    timeout: int = 90,
    urlopen_fn: Callable = urlopen,
    progress: Callable[[int, int], None] | None = None,
) -> Path:
    validate_model_entry(model)
    destination_dir = output_dir / model["id"]
    destination_dir.mkdir(parents=True, exist_ok=True)
    destination = destination_dir / model["filename"]

    if verify_model_file(model, destination):
        return destination
    if destination.exists() and not overwrite:
        raise FileExistsError(
            "An existing file failed the pinned size/SHA-256 check: {}. "
            "Use --overwrite to replace it.".format(destination)
        )

    partial = destination.with_name(destination.name + ".partial")
    promoted = False
    if partial.exists():
        partial.unlink()

    request = Request(
        build_download_url(model),
        headers={"User-Agent": USER_AGENT},
        method="GET",
    )
    expected_size = int(model["size_bytes"])
    digest = hashlib.sha256()
    downloaded = 0
    try:
        with urlopen_fn(request, timeout=timeout) as response:
            content_length = response.headers.get("Content-Length")
            if content_length:
                try:
                    advertised_size = int(content_length)
                except ValueError as exc:
                    raise ValueError("The download server returned an invalid Content-Length.") from exc
                if advertised_size != expected_size:
                    raise ValueError(
                        "The server advertises {} bytes; manifest expects {}.".format(
                            advertised_size, expected_size
                        )
                    )

            with partial.open("wb") as output:
                while True:
                    chunk = response.read(CHUNK_BYTES)
                    if not chunk:
                        break
                    downloaded += len(chunk)
                    if downloaded > expected_size:
                        raise ValueError("The downloaded file is larger than the pinned artifact.")
                    digest.update(chunk)
                    output.write(chunk)
                    if progress is not None:
                        progress(downloaded, expected_size)
                output.flush()
                os.fsync(output.fileno())

        if downloaded != expected_size:
            raise ValueError(
                "Download ended at {} bytes; expected {}.".format(downloaded, expected_size)
            )
        actual_sha = digest.hexdigest()
        if actual_sha.lower() != model["sha256"].lower():
            raise ValueError(
                "SHA-256 mismatch for {}: expected {}, got {}.".format(
                    model["id"], model["sha256"], actual_sha
                )
            )

        os.replace(str(partial), str(destination))
        promoted = True
        if not verify_model_file(model, destination):
            raise IOError("The promoted model file failed its post-download verification.")
        return destination
    except Exception:
        try:
            partial.unlink()
        except FileNotFoundError:
            pass
        if promoted:
            # Only remove a file created by this attempt, and only when it
            # fails its pinned verification. A pre-existing file is untouched.
            try:
                if destination.exists() and not verify_model_file(model, destination):
                    destination.unlink()
            except OSError:
                pass
        raise


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--model",
        action="append",
        choices=["orbis-nano", "orbis-lite", "orbis-plus"],
        help="download one catalog model; repeat to select more than one (default: all)",
    )
    parser.add_argument(
        "--output-dir",
        type=Path,
        default=ROOT / "models" / "downloads",
        help="destination folder (default: models/downloads)",
    )
    parser.add_argument("--overwrite", action="store_true", help="replace an existing invalid file")
    parser.add_argument("--verify-only", action="store_true", help="verify local files without downloading")
    parser.add_argument("--timeout", type=int, default=90, help="HTTP connection/read timeout in seconds")
    args = parser.parse_args(argv)

    if args.timeout < 1:
        parser.error("--timeout must be at least one second")

    try:
        models = load_models()
        selected = set(args.model or [m["id"] for m in models])
        chosen = [m for m in models if m["id"] in selected]
        if len(chosen) != len(selected):
            raise ValueError("A selected model id is missing from models/manifest.json.")

        failures = 0
        for model in chosen:
            folder = args.output_dir / model["id"]
            destination = folder / model["filename"]
            try:
                if args.verify_only:
                    if not verify_model_file(model, destination):
                        raise ValueError("Missing file or pinned size/SHA-256 verification failed: {}".format(destination))
                    print("{}: verified {} bytes ({})".format(
                        model["id"], model["size_bytes"], model["sha256"]
                    ))
                else:
                    last_report = [0]

                    def report(downloaded: int, expected: int) -> None:
                        if downloaded == expected or downloaded - last_report[0] >= 128 * 1024 * 1024:
                            print("{}: {:,} / {:,} bytes".format(model["id"], downloaded, expected))
                            last_report[0] = downloaded

                    path = download_model(
                        model,
                        args.output_dir,
                        overwrite=args.overwrite,
                        timeout=args.timeout,
                        progress=report,
                    )
                    print("{}: verified and saved to {}".format(model["id"], path))
            except Exception as exc:
                failures += 1
                print("{}: ERROR: {}".format(model["id"], exc), file=sys.stderr)

        if failures:
            print("{} model(s) failed verification/download.".format(failures), file=sys.stderr)
            return 1
        print("All selected OrbisAI model files passed pinned size and SHA-256 verification.")
        return 0
    except (OSError, ValueError, KeyError, json.JSONDecodeError) as exc:
        print("model download error: {}".format(exc), file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
