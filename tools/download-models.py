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
from pathlib import Path
import sys
from typing import Callable
from urllib.parse import quote
from urllib.request import Request, urlopen


ROOT = Path(__file__).resolve().parents[1]
MANIFEST_PATH = ROOT / "models" / "manifest.json"
USER_AGENT = "OrbisAI-model-downloader/2.0"
CHUNK_BYTES = 4 * 1024 * 1024


def load_models(manifest_path: Path = MANIFEST_PATH) -> list[dict]:
    data = json.loads(manifest_path.read_text(encoding="utf-8"))
    models = data.get("models")
    if not isinstance(models, list) or not models:
        raise ValueError("The model manifest does not contain a model list.")
    return models


def build_download_url(model: dict) -> str:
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
        if path.stat().st_size != model["size_bytes"]:
            return False
        return calculate_sha256(path).lower() == model["sha256"].lower()
    except (OSError, KeyError, TypeError):
        return False


def download_model(
    model: dict,
    output_dir: Path,
    overwrite: bool = False,
    timeout: int = 90,
    urlopen_fn: Callable = urlopen,
    progress: Callable[[int, int], None] | None = None,
) -> Path:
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
        if not verify_model_file(model, destination):
            raise IOError("The promoted model file failed its post-download verification.")
        return destination
    except Exception:
        try:
            partial.unlink()
        except FileNotFoundError:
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
