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
for tool in clang clang++ ld.lld cmake; do
    if ! command -v "$tool" >/dev/null 2>&1; then
        echo "Missing host build tool: $tool" >&2
        missing=1
    fi
done

if [ "$missing" -ne 0 ]; then
    exit 2
fi

echo "OpenOrbis toolchain directory and required host tools were found."
echo "This is an environment check only; it does not compile or validate an Orbis executable."
