#!/usr/bin/env bash
set -Eeuo pipefail

# PS4-OpenOrbis-Mono release template is fetched from its original upstream
# release at build time. The runtime binary is never committed to OrbisAI.
readonly RELEASE_API="https://api.github.com/repos/marcussacana/PS4-OpenOrbis-Mono/releases/tags/2.0"
readonly DOWNLOAD_URL="https://github.com/marcussacana/PS4-OpenOrbis-Mono/releases/download/2.0/DotNet.Homebrew.Template.7z"
readonly RELEASE_TAG="2.0"
readonly ASSET_ID="89999536"
readonly ASSET_NAME="DotNet.Homebrew.Template.7z"
readonly EXPECTED_SIZE="26213781"
# Captured from the verified upstream 2.0 asset used by the successful 3.2.0
# package build. Size and archive integrity are both required before extraction.
readonly EXPECTED_SHA256="62c5283e665669a615596803ddedea4ed83a98bb15b90ad899725359f0098dc2"

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DESTINATION="${1:-${MONO_TEMPLATE_DIR:-${ROOT}/build/mono-template}}"
DESTINATION="$(mkdir -p "$(dirname "$DESTINATION")" && cd "$(dirname "$DESTINATION")" && pwd)/$(basename "$DESTINATION")"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT HUP INT TERM

for command_name in curl python3 7z stat find; do
    command -v "$command_name" >/dev/null 2>&1 || {
        echo "Missing required command: $command_name" >&2
        exit 1
    }
done

echo "Checking official PS4-OpenOrbis-Mono release ${RELEASE_TAG}..."
curl --fail --silent --show-error --location --retry 3 \
    "$RELEASE_API" -o "$WORK/release.json"

python3 - "$WORK/release.json" "$RELEASE_TAG" "$ASSET_ID" "$ASSET_NAME" "$EXPECTED_SIZE" "$DOWNLOAD_URL" <<'PY'
import json
import sys

path, expected_tag, expected_id, expected_name, expected_size, expected_url = sys.argv[1:]
with open(path, "r", encoding="utf-8") as stream:
    release = json.load(stream)

if release.get("tag_name") != expected_tag:
    raise SystemExit("Unexpected PS4-OpenOrbis-Mono release tag.")

assets = [asset for asset in release.get("assets", []) if str(asset.get("id")) == expected_id]
if len(assets) != 1:
    raise SystemExit("The pinned official Mono template asset ID was not found.")

asset = assets[0]
if asset.get("name") != expected_name:
    raise SystemExit("The pinned Mono template asset name changed.")
if int(asset.get("size", -1)) != int(expected_size):
    raise SystemExit("The official Mono template asset size changed; review before updating the lock.")
if asset.get("browser_download_url") != expected_url:
    raise SystemExit("The official Mono template download URL changed.")
print("Verified release tag, asset ID, name, URL and published size.")
PY

ARCHIVE="$WORK/$ASSET_NAME"
curl --fail --location --retry 3 --output "$ARCHIVE" "$DOWNLOAD_URL"

ACTUAL_SIZE="$(stat -c '%s' "$ARCHIVE")"
if [[ "$ACTUAL_SIZE" != "$EXPECTED_SIZE" ]]; then
    echo "Mono template size mismatch: expected ${EXPECTED_SIZE}, received ${ACTUAL_SIZE}." >&2
    exit 1
fi

ACTUAL_SHA256="$(sha256sum "$ARCHIVE" | awk '{print $1}')"
if [[ "$ACTUAL_SHA256" != "$EXPECTED_SHA256" ]]; then
    echo "Mono template SHA-256 mismatch: expected ${EXPECTED_SHA256}, received ${ACTUAL_SHA256}." >&2
    exit 1
fi

echo "Testing the downloaded 7z archive..."
7z t "$ARCHIVE"

EXTRACTED="$WORK/extracted"
mkdir -p "$EXTRACTED"
7z x -y "-o${EXTRACTED}" "$ARCHIVE" >/dev/null

EBoot="$(find "$EXTRACTED" -type f -name eboot.bin -print -quit)"
MONO_PRX="$(find "$EXTRACTED" -type f -name libmonosgen-2.0.prx -print -quit)"
MONO_45="$(find "$EXTRACTED" -type d -path '*/mono/4.5' -print -quit)"
RIGHT_SPRX="$(find "$EXTRACTED" -type f -path '*/sce_sys/about/right.sprx' -print -quit)"

missing=()
[[ -n "$EBoot" ]] || missing+=("eboot.bin")
[[ -n "$MONO_PRX" ]] || missing+=("sce_module/libmonosgen-2.0.prx")
[[ -n "$MONO_45" ]] || missing+=("mono/4.5")
[[ -n "$RIGHT_SPRX" ]] || missing+=("sce_sys/about/right.sprx")

if [[ "${#missing[@]}" -gt 0 ]]; then
    printf 'The official Mono archive is missing required component(s): %s\n' "${missing[*]}" >&2
    echo "Archive paths containing relevant names:" >&2
    python3 - "$EXTRACTED" <<'PY'
from pathlib import Path
import sys

root = Path(sys.argv[1])
matches = []
for path in root.rglob("*"):
    name = path.name.lower()
    if name in {"eboot.bin", "libmonosgen-2.0.prx", "right.sprx"} or (path.is_dir() and path.name == "4.5" and path.parent.name == "mono"):
        matches.append(str(path.relative_to(root)))
for item in matches[:100]:
    print(item, file=sys.stderr)
PY
    exit 1
fi

MONO_MODULE_DIR="$(dirname "$MONO_PRX")"
MONO_ROOT="$(dirname "$MONO_45")"
SCE_SYS_ROOT="$(dirname "$(dirname "$RIGHT_SPRX")")"

rm -rf "$DESTINATION"
mkdir -p "$DESTINATION/sce_module" "$DESTINATION/mono" "$DESTINATION/sce_sys"
cp -f "$EBoot" "$DESTINATION/eboot.bin"
cp -a "$MONO_MODULE_DIR/." "$DESTINATION/sce_module/"
cp -a "$MONO_ROOT/." "$DESTINATION/mono/"
cp -a "$SCE_SYS_ROOT/." "$DESTINATION/sce_sys/"

for required in \
    "$DESTINATION/eboot.bin" \
    "$DESTINATION/sce_module/libmonosgen-2.0.prx" \
    "$DESTINATION/mono/4.5" \
    "$DESTINATION/sce_sys/about/right.sprx"; do
    [[ -e "$required" ]] || {
        echo "Assembled Mono template is missing: $required" >&2
        exit 1
    }
done

echo "PS4-OpenOrbis-Mono template ${RELEASE_TAG} assembled from the official split archive."
echo "Template directory: $DESTINATION"
echo "Archive SHA-256: $(sha256sum "$ARCHIVE" | awk '{print $1}')"
echo "Template EBOOT: $DESTINATION/eboot.bin"
