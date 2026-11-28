# llama.cpp engine dependency

OrbisAI vendors the upstream llama.cpp source as a Git submodule at `third_party/llama.cpp`.

- Upstream: https://github.com/ggml-org/llama.cpp
- Pinned commit: `786da85942d22520a5384a7a8f447422a6b4994e`
- Upstream license: MIT (keep the upstream license with the submodule)

Initialize the engine source after cloning:

```sh
git submodule update --init --recursive
```

The submodule is the actual upstream engine source, not a reimplementation or placeholder. This branch adds a CPU-first CMake integration profile. It does **not** claim that upstream llama.cpp already builds on PS4: the Orbis toolchain, missing platform facilities, thread behavior, file mapping, and compiler compatibility still need to be tested and adapted.

OrbisAI is offline-only at runtime. The engine must load a local GGUF file and must not create network requests.
