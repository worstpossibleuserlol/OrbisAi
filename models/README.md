# Local model assets

OrbisAI is offline-only at runtime. Model weights must be present in the console's local data directory before chat can start; the application must never download a model or contact an inference service.

## Initial candidate

- Model: SmolLM2 135M Instruct
- Format: GGUF
- Quantization: Q4_K_M
- Approximate artifact size: 105 MB
- Source model card: https://huggingface.co/tensorblock/SmolLM2-135M-Instruct-GGUF
- License reported by the model card: Apache-2.0

This is a small starting candidate, not a PS4 performance result. The PS4 build must validate GGUF loading and tokenizer behavior, then measure peak memory and generated tokens per second on real hardware.

## Packaging

The model binary is intentionally not committed to this source repository. A release builder must obtain the exact licensed artifact, record its SHA-256 in release metadata, and include it in the PKG or in a locally installed model-data package. Until that packaging step is completed, the manifest's `included_in_repository` field remains false and a fresh install is not self-contained.
