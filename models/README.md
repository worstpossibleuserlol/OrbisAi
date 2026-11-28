# Local model assets

OrbisAI is offline-only at runtime. Model weights must be present in the console's local data directory before chat can start; the application must never download a model or contact an inference service.

## Initial candidate

- Model: SmolLM2 135M Instruct
- Format: GGUF
- Quantization: Q4_K_M
- Approximate artifact size: 105 MB
- Manifest install path: data/models/SmolLM2-135M-Instruct-Q4_K_M.gguf, relative to the OrbisAI data root.
- Model Center default absolute path: /data/OrbisAI/models/SmolLM2-135M-Instruct-Q4_K_M.gguf.
- Source model card: https://huggingface.co/tensorblock/SmolLM2-135M-Instruct-GGUF
- License reported by the model card: Apache-2.0

This is a small starting candidate, not a PS4 performance result. The exact GGUF artifact, license, SHA-256 checksum, and tokenizer template must be confirmed for the file actually installed.

## Loading and configuration

Model Center accepts an editable full file path and loads the local file through the native llama.cpp bridge. Settings exposes CPU threads, context tokens, maximum output tokens, temperature and top-p. Values are validated and stored alongside the local PS4 conversation data; they take effect when a model is loaded.

The native engine checks the actual tokenized prompt length. The managed app includes recent user/assistant history in ChatML and uses a conservative character budget to limit context. The tokenization check remains authoritative.

## Packaging

The model binary is intentionally not committed to this source repository. A release builder must obtain the exact licensed artifact, record its SHA-256 in release metadata, and include it in the PKG or in a locally installed model-data package. Until that packaging step is completed, the manifest's included_in_repository field remains false and a fresh install is not self-contained.
