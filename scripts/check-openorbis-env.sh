#!/usr/bin/env sh
set -eu

if [ -z "${OO_PS4_TOOLCHAIN:-}" ]; then
    echo "OO_PS4_TOOLCHAIN is not set." >&2
    echo "Install the OpenOrbis toolchain and set OO_PS4_TOOLCHAIN to its root directory." >&2
    exit 2
fi

if [ ! -d "$OO_PS4_TOOLCHAIN" ]; then
    echo "OO_PS4_TOOLCHAIN does not point to a directory: $OO_PS4_TOOLCHAIN" >&2
    exit 2
fi

missing=0
# Match the exact versioned tools consumed by build-orbis-prx.sh and the
# OpenOrbis CMake toolchain. Generic clang/ld.lld binaries are not sufficient.
for tool in clang-18 clang++-18 ld.lld-18 llvm-ar-18 llvm-ranlib-18 cmake file readelf; do
    if ! command -v "$tool" >/dev/null 2>&1; then
        echo "Missing host build tool: $tool" >&2
        missing=1
    fi
done

for required in "$OO_PS4_TOOLCHAIN/link.x" \
    "$OO_PS4_TOOLCHAIN/lib/crtlib.o" \
    "$OO_PS4_TOOLCHAIN/bin/linux/create-fself" \
    "$OO_PS4_TOOLCHAIN/include/c++/v1"; do
    if [ ! -e "$required" ]; then
        echo "Missing OpenOrbis SDK component: $required" >&2
        missing=1
    fi
done

if [ "$missing" -ne 0 ]; then
    exit 2
fi

echo "OpenOrbis SDK components and the exact LLVM 18 build tools were found."
echo "This is an environment check only; it does not compile or validate an Orbis executable."
