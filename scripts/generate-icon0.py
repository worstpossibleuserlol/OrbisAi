#!/usr/bin/env python3
"""Create the PS4 ICON0.png from the exact supplied OrbisAI logo source."""

from __future__ import annotations

import argparse
import base64
import binascii
import io
import re
import sys
from pathlib import Path

try:
    from PIL import Image, ImageOps
except ImportError as exc:
    raise SystemExit("Pillow is required. Install it with: python -m pip install Pillow") from exc


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "assets" / "orbisai-logo.jpg.base64"
OUTPUT = ROOT / "package" / "sce_sys" / "icon0.png"
ICON_SIZE = 512
PADDING = 20
BACKGROUND = (7, 16, 31, 255)


def read_logo(path: Path) -> Image.Image:
    if not path.is_file():
        raise FileNotFoundError("Supplied logo source is missing: {}".format(path))

    encoded_text = path.read_text(encoding="ascii").strip()
    if encoded_text.startswith("data:") and "," in encoded_text:
        encoded_text = encoded_text.split(",", 1)[1]

    encoded = re.sub(r"\s+", "", encoded_text)
    try:
        raw = base64.b64decode(encoded, validate=True)
    except (binascii.Error, ValueError) as exc:
        raise ValueError("The supplied logo file is not valid base64 data.") from exc

    if not raw:
        raise ValueError("The supplied logo decoded to an empty image.")

    image = Image.open(io.BytesIO(raw))
    image.load()
    return image.convert("RGBA")


def generate(source: Path, destination: Path) -> None:
    logo = read_logo(source)
    available = (ICON_SIZE - PADDING * 2, ICON_SIZE - PADDING * 2)
    fitted = ImageOps.contain(logo, available, method=Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (ICON_SIZE, ICON_SIZE), BACKGROUND)
    position = (
        (ICON_SIZE - fitted.width) // 2,
        (ICON_SIZE - fitted.height) // 2,
    )
    canvas.alpha_composite(fitted, position)

    destination.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(destination, format="PNG", optimize=True)


def verify(path: Path) -> None:
    if not path.is_file():
        raise FileNotFoundError("Generated icon not found: {}".format(path))

    with Image.open(path) as icon:
        if icon.format != "PNG" or icon.size != (ICON_SIZE, ICON_SIZE):
            raise ValueError(
                "ICON0 must be a 512x512 PNG; found {} {}.".format(
                    icon.format, icon.size
                )
            )
        icon.verify()


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true",
                        help="only validate an already generated icon0.png")
    args = parser.parse_args()

    try:
        if not args.check:
            generate(SOURCE, OUTPUT)
        verify(OUTPUT)
    except (OSError, ValueError) as exc:
        print("icon generation failed: {}".format(exc), file=sys.stderr)
        return 1

    print("PS4 launcher icon verified: {}".format(OUTPUT.relative_to(ROOT)))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
