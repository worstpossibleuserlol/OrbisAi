<p align="center">
  <img src="assets/orbisai-logo.jpg" alt="OrbisAI logo" width="320" />
</p>

# OrbisAI

OrbisAI is a strictly offline AI assistant designed for jailbroken PlayStation 4 consoles. It is intended to run a compact local language model directly on the console: no network connection, API key, or account login is required at runtime.

## Project direction

- **Platform:** PlayStation 4 (Orbis)
- **Inference engine:** [llama.cpp](https://github.com/ggml-org/llama.cpp), pinned as a Git submodule
- **Model candidate:** SmolLM2 135M Instruct in GGUF format
- **Execution:** CPU-first, with conservative build flags until PS4 hardware testing proves which optimizations are safe
- **Runtime:** local model files and local conversation storage only

## Development branches

- [engine/llama-cpp-orbis](../../tree/engine/llama-cpp-orbis) — pinned inference engine and Orbis CMake profile
- [feature/model-smollm2](../../tree/feature/model-smollm2) — local GGUF model manifest and runtime defaults
- [feature/controller-ui](../../tree/feature/controller-ui) — DualShock 4 action map and chat navigation state
- [feature/local-storage](../../tree/feature/local-storage) — bounded local conversation format and portable tests
- [ci/ps4-validation](../../tree/ci/ps4-validation) — combined development branch with host-validation workflow

## Development status

The repository now contains an engine integration scaffold and separate feature branches. The llama.cpp upstream source is pinned as a real Git submodule, but upstream does not provide a verified PS4/Orbis target. An Orbis-specific port and actual console build are still required. The model weights are not yet included, and smooth performance has not been measured on PS4 hardware.
