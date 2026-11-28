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

ROOT="$(cd "$(dirname "\${BASH_SOURCE[0]}")/.." && pwd)"
DESTINATION="\${1:-\${MONO_TEMPLATE_DIR:-\${ROOT}/build/mono-template}}"
DESTINATION="$(mkdir -p "$(dirname "$DESTINATION")" && cd "$(dirname "$DESTINATION")" && pwd)/$(basename "$DESTINATION")"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT HUP INT TERM

for command_name in curl python3 7z stat find; do
    command -v "$command_name" >/dev/null 2>&1 || {
        echo "Missing required command: $command_name" >&2
        exit 1
    }
done

echo "Checking official PS4-OpenOrbis-Mono release \${RELEASE_TAG}..."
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
    echo "Mono template size mismatch: expected \${EXPECTED_SIZE}, received \${ACTUAL_SIZE}." >&2
    exit 1
fi

echo "Testing the downloaded 7z archive..."
7z t "$ARCHIVE"

EXTRACTED="$WORK/extracted"
mkdir -p "$EXTRACTED"
7z x -y "-o\${EXTRACTED}" "$ARCHIVE" >/dev/null

EBoot="$(find "$EXTRACTED" -type f -name eboot.bin -print -quit)"
if [[ -z "$EBoot" ]]; then
    echo "The official Mono archive contains no eboot.bin." >&2
    find "$EXTRACTED" -maxdepth 4 -type f | head -100 >&2
    exit 1
fi

SOURCE_ROOT="$(dirname "$EBoot")"
for required in \
    "eboot.bin" \
    "sce_module/libmonosgen-2.0.prx" \
    "mono/4.5"; do
    if [[ ! -e "$SOURCE_ROOT/$required" ]]; then
        echo "The extracted Mono template is missing: $required" >&2
        echo "Detected EBOOT directory: $SOURCE_ROOT" >&2
        find "$EXTRACTED" -maxdepth 5 -type f | head -150 >&2
        exit 1
    fi
done

rm -rf "$DESTINATION"
mkdir -p "$DESTINATION"
cp -a "$SOURCE_ROOT/." "$DESTINATION/"

echo "PS4-OpenOrbis-Mono template \${RELEASE_TAG} is ready."
echo "Template directory: $DESTINATION"
echo "Archive SHA-256: $(sha256sum "$ARCHIVE" | awk '{print $1}')"
echo "Template EBOOT: $DESTINATION/eboot.bin"
