#!/usr/bin/env python3
"""Generate OrbisAI-owned PS4 launch images; never ship Mono template artwork."""

from __future__ import annotations

import argparse
import base64
import binascii
import io
import re
import sys
from pathlib import Path

try:
    from PIL import Image, ImageDraw, ImageFont, ImageOps
except ImportError as exc:
    raise SystemExit("Pillow is required. Install it with: python -m pip install Pillow") from exc


ROOT = Path(__file__).resolve().parents[1]
LOGO_SOURCE = ROOT / "assets" / "orbisai-logo.jpg.base64"
OUTPUT_DIR = ROOT / "package" / "sce_sys"
PIC0 = OUTPUT_DIR / "pic0.png"
PIC1 = OUTPUT_DIR / "pic1.png"
BACKGROUND = (7, 16, 31)
NAVY = (10, 25, 49)
BLUE = (18, 58, 121)
CYAN = (23, 184, 232)
WHITE = (244, 247, 255)
MUTED = (166, 186, 215)
METADATA_KEY = "Software"
METADATA_VALUE = "OrbisAI 3.1.0 launch artwork generator"


def read_logo(path: Path) -> Image.Image:
    if not path.is_file():
        raise FileNotFoundError("Supplied OrbisAI logo is missing: {}".format(path))
    encoded_text = path.read_text(encoding="ascii").strip()
    if encoded_text.startswith("data:") and "," in encoded_text:
        encoded_text = encoded_text.split(",", 1)[1]
    try:
        raw = base64.b64decode(re.sub(r"\s+", "", encoded_text), validate=True)
    except (binascii.Error, ValueError) as exc:
        raise ValueError("The supplied OrbisAI logo is not valid base64 data.") from exc
    if not raw:
        raise ValueError("The supplied OrbisAI logo decoded to an empty image.")
    image = Image.open(io.BytesIO(raw))
    image.load()
    return image.convert("RGBA")


def load_font(size: int, bold: bool = False) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    candidates = (
        [
            "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
            "/usr/share/fonts/truetype/liberation2/LiberationSans-Bold.ttf",
        ]
        if bold
        else [
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/truetype/liberation2/LiberationSans-Regular.ttf",
        ]
    )
    for candidate in candidates:
        if Path(candidate).is_file():
            return ImageFont.truetype(candidate, size=size)
    try:
        return ImageFont.truetype("DejaVuSans-Bold.ttf" if bold else "DejaVuSans.ttf", size=size)
    except OSError:
        return ImageFont.load_default()


def gradient(width: int, height: int) -> Image.Image:
    image = Image.new("RGB", (width, height))
    pixels = image.load()
    for y in range(height):
        vertical = y / max(1, height - 1)
        for x in range(width):
            horizontal = x / max(1, width - 1)
            blend = min(1.0, vertical * 0.66 + horizontal * 0.20)
            pixels[x, y] = tuple(
                int(BACKGROUND[channel] * (1.0 - blend) + NAVY[channel] * blend)
                for channel in range(3)
            )
    return image.convert("RGBA")


def add_background_details(canvas: Image.Image) -> None:
    width, height = canvas.size
    draw = ImageDraw.Draw(canvas, "RGBA")
    draw.ellipse(
        (int(width * 0.61), -int(height * 0.55), int(width * 1.14), int(height * 0.88)),
        fill=(23, 86, 160, 38),
    )
    draw.ellipse(
        (int(width * 0.70), int(height * 0.20), int(width * 1.05), int(height * 0.88)),
        outline=(23, 184, 232, 48),
        width=max(1, width // 600),
    )
    line_step = max(24, width // 48)
    for x in range(-height, width, line_step * 2):
        draw.line((x, height, x + height, 0), fill=(94, 143, 196, 15), width=1)
    draw.rectangle((0, height - max(5, height // 130), width, height), fill=(*CYAN, 210))


def add_logo(canvas: Image.Image, logo: Image.Image, bounds: tuple[int, int, int, int]) -> None:
    left, top, right, bottom = bounds
    fitted = ImageOps.contain(
        logo,
        (max(1, right - left), max(1, bottom - top)),
        method=Image.Resampling.LANCZOS,
    )
    position = (left + (right - left - fitted.width) // 2,
                top + (bottom - top - fitted.height) // 2)
    canvas.alpha_composite(fitted, position)


def save_image(image: Image.Image, destination: Path) -> None:
    destination.parent.mkdir(parents=True, exist_ok=True)
    image.info[METADATA_KEY] = METADATA_VALUE
    image.save(destination, format="PNG", optimize=True, pnginfo=png_info())


def png_info():
    from PIL.PngImagePlugin import PngInfo

    info = PngInfo()
    info.add_text(METADATA_KEY, METADATA_VALUE)
    return info


def generate_pic1(logo: Image.Image) -> Image.Image:
    width, height = 1920, 1080
    canvas = gradient(width, height)
    add_background_details(canvas)
    add_logo(canvas, logo, (190, 250, 690, 790))

    draw = ImageDraw.Draw(canvas, "RGBA")
    draw.rounded_rectangle((760, 310, 765, 755), radius=2, fill=(*CYAN, 220))
    draw.text((830, 355), "ORBISAI", font=load_font(112, True), fill=WHITE, stroke_width=0)
    draw.text(
        (838, 505),
        "OFFLINE AI WORKSPACE",
        font=load_font(36, True),
        fill=CYAN,
    )
    draw.text(
        (840, 590),
        "LOCAL MODELS  •  PRIVATE CONVERSATIONS",
        font=load_font(27, False),
        fill=MUTED,
    )
    draw.text(
        (840, 652),
        "BUILT FOR PLAYSTATION 4",
        font=load_font(25, False),
        fill=MUTED,
    )
    draw.text(
        (145, 930),
        "NANO  /  LITE  /  PLUS",
        font=load_font(23, True),
        fill=(190, 207, 230, 220),
    )
    return canvas


def generate_pic0(logo: Image.Image) -> Image.Image:
    width, height = 310, 176
    canvas = gradient(width, height)
    draw = ImageDraw.Draw(canvas, "RGBA")
    draw.ellipse((215, -70, 365, 90), fill=(23, 86, 160, 38))
    draw.rectangle((0, height - 3, width, height), fill=(*CYAN, 210))
    add_logo(canvas, logo, (12, 18, 125, 155))
    draw.rounded_rectangle((139, 28, 141, 145), radius=1, fill=(*CYAN, 220))
    draw.text((153, 56), "ORBISAI", font=load_font(22, True), fill=WHITE)
    draw.text((154, 90), "OFFLINE AI", font=load_font(14, True), fill=CYAN)
    draw.text((154, 113), "PS4 WORKSPACE", font=load_font(11, False), fill=MUTED)
    return canvas


def verify_image(path: Path, expected_size: tuple[int, int]) -> None:
    if not path.is_file():
        raise FileNotFoundError("Generated launch image is missing: {}".format(path))
    with Image.open(path) as image:
        if image.format != "PNG" or image.size != expected_size:
            raise ValueError(
                "{} must be a {}x{} PNG; found {} {}.".format(
                    path.name, expected_size[0], expected_size[1], image.format, image.size
                )
            )
        if image.info.get(METADATA_KEY) != METADATA_VALUE:
            raise ValueError("{} is not the generated OrbisAI launch image; refusing stale template artwork.".format(path.name))
        image.verify()


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true",
                        help="validate already generated OrbisAI pic0.png and pic1.png")
    args = parser.parse_args()
    try:
        if not args.check:
            logo = read_logo(LOGO_SOURCE)
            save_image(generate_pic0(logo), PIC0)
            save_image(generate_pic1(logo), PIC1)
        verify_image(PIC0, (310, 176))
        verify_image(PIC1, (1920, 1080))
    except (OSError, ValueError) as exc:
        print("OrbisAI launch artwork generation failed: {}".format(exc), file=sys.stderr)
        return 1
    print("OrbisAI launch artwork verified: sce_sys/pic0.png (310x176), pic1.png (1920x1080).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
