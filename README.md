# OrbisAI

OrbisAI is a strictly offline AI assistant designed for jailbroken PlayStation 4 consoles. It is intended to run a compact local language model directly on the console: no network connection, API key, or account login is required at runtime.

## Project direction

- **Platform:** PlayStation 4 (Orbis)
- **Inference engine:** [llama.cpp](https://github.com/ggml-org/llama.cpp), pinned as a Git submodule
- **Model candidate:** SmolLM2 135M Instruct in GGUF format
- **Execution:** CPU-first, with conservative build flags until PS4 hardware testing proves which optimizations are safe
- **Runtime:** local model files and local conversation storage only

## Development status

This repository is an early engineering scaffold. A pinned copy of the inference engine and separate feature branches are being prepared. The upstream llama.cpp project does not provide a verified PS4/Orbis target, so an Orbis-specific port and an actual console build are still required. No smooth-performance or hardware-compatibility claim is made until it is measured on a real PS4.

See the feature branches for the engine integration, model manifest, controller UI, local conversation storage, and validation workflow.
