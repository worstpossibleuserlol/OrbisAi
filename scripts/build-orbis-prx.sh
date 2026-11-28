#!/usr/bin/env bash
set -Eeuo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
: "${OO_PS4_TOOLCHAIN:?Set OO_PS4_TOOLCHAIN to the extracted OpenOrbis SDK root}"

SDK="$(cd "$OO_PS4_TOOLCHAIN" && pwd)"
BUILD="${ROOT}/build/orbis-ps4"
OUTPUT_DIR="${ROOT}/package/sce_module"
PRX_NAME="liborbisai_native.prx"
PAID_ID="0x3800000000000011"

for required in "${SDK}/link.x" "${SDK}/lib/crtlib.o" "${SDK}/bin/linux/create-fself"; do
    if [[ ! -f "$required" ]]; then
        echo "Missing OpenOrbis toolchain component: $required" >&2
        exit 1
    fi
done

command -v clang-18 >/dev/null
command -v clang++-18 >/dev/null
command -v ld.lld-18 >/dev/null

rm -rf "$BUILD"
mkdir -p "$BUILD" "$OUTPUT_DIR"

cmake -S "${ROOT}/engine" -B "$BUILD" \
    -DCMAKE_TOOLCHAIN_FILE="${ROOT}/cmake/toolchains/openorbis-ps4.cmake" \
    -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_C_COMPILER=clang-18 \
    -DCMAKE_CXX_COMPILER=clang++-18 \
    -DORBISAI_LLAMA_SOURCE_DIR="${ROOT}/third_party/llama.cpp" \
    -DGGML_NATIVE=OFF \
    -DGGML_OPENMP=OFF \
    -DGGML_BACKEND_DL=OFF \
    -DGGML_CPU_ALL_VARIANTS=OFF \
    -DGGML_AVX=OFF \
    -DGGML_AVX2=OFF \
    -DGGML_AVX512=OFF \
    -DGGML_SSE42=OFF \
    -DGGML_CUDA=OFF \
    -DGGML_VULKAN=OFF \
    -DGGML_METAL=OFF \
    -DGGML_BLAS=OFF \
    -DGGML_RPC=OFF

cmake --build "$BUILD" --target orbisai_native --parallel 2

mapfile -t ARCHIVES < <(
    find "$BUILD" -type f \
        \( -name 'liborbisai_native.a' -o -name 'libllama.a' -o -name 'libggml*.a' \) \
        -print | sort
)

if [[ ${#ARCHIVES[@]} -lt 3 ]]; then
    printf 'Expected native, llama and ggml static archives; found %s:\n' "${#ARCHIVES[@]}" >&2
    printf '  %s\n' "${ARCHIVES[@]:-<none>}" >&2
    exit 1
fi

ELF="${BUILD}/orbisai_native.elf"
OELF="${BUILD}/orbisai_native.oelf"
PRX="${OUTPUT_DIR}/${PRX_NAME}"

LINK_ARGS=()
for archive in "${ARCHIVES[@]}"; do
    LINK_ARGS+=("$archive")
done

clang++-18 \
    --target=x86_64-pc-freebsd12-elf \
    -fuse-ld=lld-18 \
    -fPIC -funwind-tables \
    -DPS4 -D_LIBUNWIND_IS_BAREMETAL=1 \
    -isysroot "$SDK" \
    -isystem "${SDK}/include" \
    -isystem "${SDK}/include/c++/v1" \
    -nostdlib -pie \
    -Wl,--script="${SDK}/link.x" \
    -Wl,--eh-frame-hdr \
    -Wl,--export-dynamic \
    -L"${SDK}/lib" \
    -Wl,--start-group \
    -Wl,--whole-archive "${LINK_ARGS[@]}" -Wl,--no-whole-archive \
    -Wl,--end-group \
    -lc -lc++ -lkernel \
    "${SDK}/lib/crtlib.o" \
    -o "$ELF"

"$SDK/bin/linux/create-fself" \
    "-in=$ELF" \
    "-out=$OELF" \
    "--lib=$PRX_NAME" \
    --paid "$PAID_ID"

if [[ ! -s "$PRX" ]]; then
    echo "create-fself did not produce the expected PRX at $PRX" >&2
    echo "Files in package/sce_module:" >&2
    find "$OUTPUT_DIR" -maxdepth 1 -type f -printf '%f %s bytes\n' >&2
    exit 1
fi

file "$ELF" "$OELF" "$PRX"
readelf -h "$ELF"
readelf -Ws "$ELF" | grep -E 'orbisai_engine_(create|load_model|generate|cancel|is_ready)' || {
    echo "Native inference exports are missing from the linked ELF." >&2
    exit 1
}

echo "Built PS4 native inference PRX: $PRX"
