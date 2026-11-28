#!/usr/bin/env sh
set -eu

repo_root="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
cd "$repo_root"

expected="$(git ls-tree HEAD third_party/llama.cpp | awk '{print $3}')"
if [ -z "$expected" ]; then
    echo "ERROR: third_party/llama.cpp is not recorded as a Git submodule." >&2
    exit 1
fi

if [ ! -d third_party/llama.cpp/.git ] && [ ! -f third_party/llama.cpp/.git ]; then
    echo "ERROR: llama.cpp submodule is not initialized. Run git submodule update --init --recursive." >&2
    exit 1
fi

actual="$(git -C third_party/llama.cpp rev-parse HEAD)"
if [ "$actual" != "$expected" ]; then
    echo "ERROR: submodule checkout mismatch: expected $expected, got $actual" >&2
    exit 1
fi

test -f third_party/llama.cpp/include/llama.h
echo "llama.cpp submodule is initialized at pinned commit $actual"
