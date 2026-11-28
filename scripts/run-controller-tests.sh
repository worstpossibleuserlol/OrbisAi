#!/usr/bin/env sh
set -eu

repo_root="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
build_dir="$(mktemp -d)"
trap 'rm -rf "$build_dir"' EXIT HUP INT TERM

cxx="${CXX:-c++}"
"$cxx" -std=c++17 -Wall -Wextra -Werror -pedantic \
    -I"$repo_root/include" \
    "$repo_root/src/ui/chat_ui_state.cpp" \
    "$repo_root/tests/controller_state_test.cpp" \
    -o "$build_dir/controller-state-test"

"$build_dir/controller-state-test"
