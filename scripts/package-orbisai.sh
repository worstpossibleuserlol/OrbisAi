#!/usr/bin/env bash
set -Eeuo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
: "${OO_PS4_TOOLCHAIN:?Set OO_PS4_TOOLCHAIN to an extracted OpenOrbis SDK}"
: "${MONO_TEMPLATE_DIR:?Set MONO_TEMPLATE_DIR to a locally obtained PS4-OpenOrbis-Mono release template}"

SDK="$(cd "$OO_PS4_TOOLCHAIN" && pwd)"
TEMPLATE="$(cd "$MONO_TEMPLATE_DIR" && pwd)"
APP_OUTPUT="${APP_OUTPUT_DIR:-${ROOT}/app/OrbisAI.UI/bin/Release}"
NATIVE_PRX="${NATIVE_PRX_PATH:-${ROOT}/package/sce_module/liborbisai_native.prx}"
ICON="${ROOT}/package/sce_sys/icon0.png"
PIC0="${ROOT}/package/sce_sys/pic0.png"
PIC1="${ROOT}/package/sce_sys/pic1.png"
STAGE="${ROOT}/package/stage"
OUTPUT="${PKG_OUTPUT_DIR:-${ROOT}/dist}"
MODEL_SOURCE_DIR="${MODEL_SOURCE_DIR:-${ROOT}/models/downloads}"

TITLE="OrbisAI"
APP_VER="03.20"
PKG_NAME="OrbisAI_3.2.0.pkg"
TITLE_ID="${ORBI_TITLE_ID:-ORBI26001}"
CONTENT_ID="${ORBI_CONTENT_ID:-IV0000-ORBI26001_00-ORBISAI000000000}"

TOOLS="${SDK}/bin/linux"
PKG_TOOL="${PKG_TOOL_PATH:-${TOOLS}/PkgTool.Core}"
CREATE_GP4="${TOOLS}/create-gp4"

fail() {
    echo "package staging failed: $*" >&2
    exit 1
}

[[ -f "${TEMPLATE}/eboot.bin" ]] || fail "Mono template is missing eboot.bin"
[[ -f "${TEMPLATE}/sce_module/libmonosgen-2.0.prx" ]] || fail "Mono template is missing libmonosgen-2.0.prx"
[[ -d "${TEMPLATE}/mono/4.5" ]] || fail "Mono template is missing mono/4.5"
[[ -f "${APP_OUTPUT}/main.exe" ]] || fail "managed UI build did not produce main.exe in ${APP_OUTPUT}"
[[ -f "${NATIVE_PRX}" ]] || fail "native inference PRX is missing: ${NATIVE_PRX}"
[[ -f "${ICON}" ]] || fail "generated launcher icon is missing: ${ICON}"
[[ -f "${PIC0}" ]] || fail "generated OrbisAI launch info image is missing: ${PIC0}"
[[ -f "${PIC1}" ]] || fail "generated OrbisAI launch splash image is missing: ${PIC1}"
[[ -x "${PKG_TOOL}" ]] || fail "PkgTool.Core is missing or not executable: ${PKG_TOOL}"
[[ -x "${CREATE_GP4}" ]] || fail "create-gp4 is missing or not executable: ${CREATE_GP4}"

[[ "${TITLE_ID}" =~ ^[A-Z]{4}[0-9]{5}$ ]] || fail "TITLE_ID must be four uppercase letters followed by five digits"
[[ "${CONTENT_ID}" =~ ^[A-Z0-9]{6}-${TITLE_ID}_00-[A-Z0-9]{16}$ ]] || fail "CONTENT_ID has an invalid PS4 content-ID shape or mismatched title ID"

# Validate all manifest fields before touching the staging tree.
python3 "${ROOT}/tools/validate-model-manifest.py"

rm -rf "${STAGE}"
mkdir -p "${STAGE}" "${OUTPUT}"

# Start from the official PS4-OpenOrbis-Mono template. The fetch script and
# final-package workflow download it from the upstream 2.0 release at build time.
# Keep the runtime binary out of the OrbisAI source tree.
cp -a "${TEMPLATE}/." "${STAGE}/"

cp -f "${APP_OUTPUT}/main.exe" "${STAGE}/main.exe"
if [[ -f "${APP_OUTPUT}/main.exe.config" ]]; then
    cp -f "${APP_OUTPUT}/main.exe.config" "${STAGE}/main.exe.config"
fi

mkdir -p "${STAGE}/mono/4.5"
find "${APP_OUTPUT}" -maxdepth 1 -type f -name '*.dll' -print0 |
    while IFS= read -r -d '' assembly; do
        cp -f "$assembly" "${STAGE}/mono/4.5/"
    done

mkdir -p "${STAGE}/sce_module"
cp -f "${NATIVE_PRX}" "${STAGE}/sce_module/liborbisai_native.prx"

mkdir -p "${STAGE}/sce_sys"
cp -f "${ICON}" "${STAGE}/sce_sys/icon0.png"
# Never ship the upstream Mono sample's PIC0/PIC1 artwork. Replace both PS4
# launch images with generated OrbisAI branding after copying the runtime template.
cp -f "${PIC0}" "${STAGE}/sce_sys/pic0.png"
cp -f "${PIC1}" "${STAGE}/sce_sys/pic1.png"
python3 "${ROOT}/scripts/generate-splash-assets.py" --check

# Put the three exact GGUF models inside the same installed PS4 application package.
python3 - "${ROOT}/models/manifest.json" "${MODEL_SOURCE_DIR}" "${STAGE}" <<'PY'
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import shutil
import sys

manifest = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
source_root = Path(sys.argv[2])
stage_root = Path(sys.argv[3])
models = manifest.get("models", [])
required = {"orbis-nano", "orbis-lite", "orbis-plus"}
if len(models) != 3 or {m.get("id") for m in models} != required:
    raise SystemExit("Expected exactly Orbis Nano, Lite and Plus in the model manifest.")

total = 0
stage_root = stage_root.resolve()

for model in models:
    model_id = model["id"]
    filename = model.get("filename")
    install_path = model.get("install_path")
    if not isinstance(filename, str) or not filename.endswith(".gguf") or (
        filename in (".gguf", ".", "..") or "/" in filename or "\\" in filename or
        ":" in filename or any(ord(character) < 32 for character in filename)
    ):
        raise SystemExit(f"{model_id}: unsafe model filename.")

    if not isinstance(install_path, str) or not install_path:
        raise SystemExit(f"{model_id}: install_path is missing.")
    relative = PurePosixPath(install_path)
    install_segments = install_path.split("/")
    if (
        relative.is_absolute() or not relative.parts or
        any(segment in ("", ".", "..") for segment in install_segments) or
        "\\" in install_path or ":" in install_path or
        any(ord(character) < 32 for character in install_path) or
        relative.parts[0] != "models" or relative.name != filename
    ):
        raise SystemExit(f"{model_id}: install_path must be a safe models/ relative path matching the filename.")

    destination = stage_root.joinpath(*relative.parts)
    resolved_destination = destination.resolve()
    try:
        contained = os.path.commonpath((str(stage_root), str(resolved_destination))) == str(stage_root)
    except ValueError:
        contained = False
    if not contained:
        raise SystemExit(f"{model_id}: install_path escapes the package staging directory.")

    source = source_root / model_id / filename
    expected_size = int(model["size_bytes"])
    expected_hash = model["sha256"].lower()

    if not source.is_file() or source.stat().st_size != expected_size:
        raise SystemExit(f"{model_id}: model file is absent or has the wrong byte size.")
    digest = hashlib.sha256()
    with source.open("rb") as stream:
        if stream.read(4) != b"GGUF":
            raise SystemExit(f"{model_id}: GGUF magic is missing.")
        stream.seek(0)
        while True:
            block = stream.read(8 * 1024 * 1024)
            if not block:
                break
            digest.update(block)
    if digest.hexdigest() != expected_hash:
        raise SystemExit(f"{model_id}: pinned SHA-256 mismatch.")

    destination.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, destination)
    if destination.stat().st_size != expected_size:
        raise SystemExit(f"{model_id}: staged copy size mismatch.")
    staged_digest = hashlib.sha256()
    with destination.open("rb") as stream:
        while True:
            block = stream.read(8 * 1024 * 1024)
            if not block:
                break
            staged_digest.update(block)
    if staged_digest.hexdigest() != expected_hash:
        raise SystemExit(f"{model_id}: staged copy SHA-256 mismatch.")
    total += expected_size
    print(f"Bundled {model_id}: {expected_size:,} bytes; SHA-256 verified.")

if total != 1740859392:
    raise SystemExit(f"Unexpected total GGUF size: {total:,} bytes.")
print(f"All three model weights staged under /app0/models ({total:,} bytes).")
PY

SFO="${STAGE}/sce_sys/param.sfo"
rm -f "${SFO}"
"${PKG_TOOL}" sfo_new "${SFO}"
"${PKG_TOOL}" sfo_setentry "${SFO}" APP_TYPE --type Integer --maxsize 4 --value 1
"${PKG_TOOL}" sfo_setentry "${SFO}" APP_VER --type Utf8 --maxsize 8 --value "${APP_VER}"
"${PKG_TOOL}" sfo_setentry "${SFO}" ATTRIBUTE --type Integer --maxsize 4 --value 0
"${PKG_TOOL}" sfo_setentry "${SFO}" CATEGORY --type Utf8 --maxsize 4 --value gde
"${PKG_TOOL}" sfo_setentry "${SFO}" CONTENT_ID --type Utf8 --maxsize 48 --value "${CONTENT_ID}"
"${PKG_TOOL}" sfo_setentry "${SFO}" DOWNLOAD_DATA_SIZE --type Integer --maxsize 4 --value 0
"${PKG_TOOL}" sfo_setentry "${SFO}" SYSTEM_VER --type Integer --maxsize 4 --value 0
"${PKG_TOOL}" sfo_setentry "${SFO}" TITLE --type Utf8 --maxsize 128 --value "${TITLE}"
"${PKG_TOOL}" sfo_setentry "${SFO}" TITLE_ID --type Utf8 --maxsize 12 --value "${TITLE_ID}"
"${PKG_TOOL}" sfo_setentry "${SFO}" VERSION --type Utf8 --maxsize 8 --value "${APP_VER}"

(
    cd "${STAGE}"
    FILES="$(find . -type f ! -name '*.gp4' ! -name '*.pkg' -printf '%P\n' | sort | paste -sd' ' -)"
    "${CREATE_GP4}" -out OrbisAI.gp4 --content-id="${CONTENT_ID}" --files "$FILES"

    # OpenOrbis' create-gp4 omits the nested Mono directory nodes on this
    # layout. The upstream PS4-OpenOrbis-Mono Makefile applies this same GP4 fix.
    python3 - OrbisAI.gp4 <<'PY'
from pathlib import Path
import re
import sys

gp4 = Path(sys.argv[1])
content = gp4.read_text(encoding="utf-8")
sce_sys = '<dir targ_name="sce_sys">'

def ensure_directory_tree(text, parent_name, child_names, sibling_marker):
    opening = f'<dir targ_name="{parent_name}">'
    self_closing = f'<dir targ_name="{parent_name}" />'
    child_nodes = ''.join(
        f'\n\t\t\t<dir targ_name="{child}" />' for child in child_names
    )
    nested = opening + child_nodes + '\n\t\t</dir>\n\t\t'

    if self_closing in text:
        text = text.replace(self_closing, nested.rstrip(), 1)
        return text
    if opening not in text:
        if sibling_marker not in text:
            raise SystemExit(f"Generated GP4 has no insertion point for {parent_name}.")
        return text.replace(sibling_marker, nested + sibling_marker, 1)

    # If create-gp4 emitted an empty or incomplete parent node, add only the
    # missing child nodes before that parent's matching closing tag.
    parent_start = text.index(opening)
    token_re = re.compile(r'<dir\b[^>]*>|</dir>')
    depth = 0
    close_start = None
    for match in token_re.finditer(text, parent_start):
        token = match.group(0)
        if token == '</dir>':
            depth -= 1
            if depth == 0:
                close_start = match.start()
                break
        elif not token.endswith('/>'):
            depth += 1

    if close_start is None:
        raise SystemExit(f"Generated GP4 has an unterminated {parent_name} directory node.")

    block = text[parent_start:close_start]
    missing = [
        child for child in child_names
        if f'<dir targ_name="{child}"' not in block
    ]
    if missing:
        addition = ''.join(
            f'\n\t\t\t<dir targ_name="{child}" />' for child in missing
        )
        text = text[:close_start] + addition + '\n\t\t' + text[close_start:]
    return text


if sce_sys not in content:
    raise SystemExit("Generated GP4 has no sce_sys directory node.")

# LibOrbisPkg resolves every file's parent from explicit GP4 directory nodes;
# it does not synthesize missing parents from a file's TargetPath.
content = ensure_directory_tree(content, "mono", ["4.5"], sce_sys)
content = ensure_directory_tree(content, "models", ["nano", "lite", "plus"], sce_sys)

for required in (
    '<dir targ_name="mono">',
    '<dir targ_name="4.5" />',
    '<dir targ_name="models">',
    '<dir targ_name="nano" />',
    '<dir targ_name="lite" />',
    '<dir targ_name="plus" />',
    '<dir targ_name="sce_sys">'
):
    if required not in content:
        raise SystemExit("Generated GP4 is missing a required directory node: " + required)

gp4.write_text(content, encoding="utf-8")
print("Verified GP4 contains Mono and all three bundled-model directory trees.")
PY

    "${PKG_TOOL}" pkg_build OrbisAI.gp4 .
)

PKG="${STAGE}/${CONTENT_ID}.pkg"
[[ -s "${PKG}" ]] || {
    echo "PkgTool did not produce the expected package. Generated files:" >&2
    find "${STAGE}" -maxdepth 2 -type f -printf '%P %s bytes\n' >&2
    fail "expected ${PKG}"
}

# Validate the PKG container header and minimum structure. OpenOrbis
# PkgTool.Core's documented build interface is pkg_build; do not invoke
# undocumented validation subcommands.
python3 - "${PKG}" <<'PY'
import os
import sys

path = sys.argv[1]
with open(path, "rb") as package:
    magic = package.read(4)

if magic != bytes.fromhex("7f434e54"):
    raise SystemExit("Generated file does not have the expected PS4 PKG header.")
if os.path.getsize(path) < 1024 * 1024:
    raise SystemExit("Generated PS4 PKG is unexpectedly small.")
if os.path.getsize(path) >= 2 * 1024 * 1024 * 1024:
    raise SystemExit("PKG must stay below GitHub release asset limit of 2 GiB.")
print("PS4 PKG header and file size validated; package is below 2 GiB.")
PY

mkdir -p "${OUTPUT}"
cp -f "${PKG}" "${OUTPUT}/${PKG_NAME}"
file "${OUTPUT}/${PKG_NAME}"
sha256sum "${OUTPUT}/${PKG_NAME}"
echo "Created ${OUTPUT}/${PKG_NAME}"
echo "Title ID: ${TITLE_ID}"
echo "Content ID: ${CONTENT_ID}"
echo "All three GGUF model files are bundled under /app0/models; no import or separate download is required."
