#!/usr/bin/env bash
set -Eeuo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BIN="${ORBISAI_MODEL_SMOKE_BIN:-$ROOT/build/llama-host/orbisai_model_smoke_test}"
if [[ $# -ne 3 ]]; then
    echo "Usage: $0 <nano.gguf> <qwen3.gguf> <qwen2.5.gguf>" >&2
    exit 2
fi
if [[ ! -x "$BIN" ]]; then
    echo "Smoke-test binary not found: $BIN" >&2
    echo "Build it with: cmake --build build/llama-host --target orbisai_model_smoke_test" >&2
    exit 1
fi
for path in "$@"; do
    [[ -f "$path" ]] || { echo "GGUF model file not found: $path" >&2; exit 1; }
done
"$BIN" "$1" llama
"$BIN" "$2" qwen3
"$BIN" "$3" qwen2
