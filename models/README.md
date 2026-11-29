# OrbisAI 2.0.0 model catalog

The application presents three local assistant identities. The labels Orbis Nano, Orbis Lite and Orbis Plus are OrbisAI product names; the base-model identities remain visible in technical model information and attribution.

| Assistant | Base model | GGUF quantization | Listed GGUF size |
|---|---|---|---:|
| Orbis Nano | HuggingFaceTB/SmolLM2-360M-Instruct | Q4_K_M | about 271 MB |
| Orbis Lite | Qwen/Qwen3-0.6B | Q4_K_M | about 484 MB |
| Orbis Plus | Qwen/Qwen2.5-1.5B-Instruct | Q4_K_M | about 986 MB |

These figures are estimates taken from the currently listed GGUF artifacts, not final download measurements. Together they total about 1,741 MB before the application, runtime, temporary import space, cache and backups. The planned total-install ceiling of 2,000 MB is therefore not yet demonstrated.

## Quantization selection

All three catalog entries use Q4_K_M. The importer validates GGUF `general.file_type` (15, `MOSTLY_Q4_K_M`) as well as architecture and chat-template metadata, so a different majority quantization cannot be silently installed into a Q4_K_M slot. Orbis Lite uses Q4_K_M rather than the legacy Q4_0 candidate. The Qwen3 GGUF catalog labels Q4_0 as a legacy quantization with very high quality loss and recommends Q4_K_M as the balanced option. The estimated increase is about 15 MB; confirm actual file byte size when importing.

## Integrity and licensing

The base-model cards report Apache-2.0 for all three candidates:

- SmolLM2: https://huggingface.co/HuggingFaceTB/SmolLM2-360M-Instruct
- Qwen3: https://huggingface.co/Qwen/Qwen3-0.6B
- Qwen2.5: https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct

The GGUF conversion/quantization repository is recorded separately from the base-model repository. Before a release file is accepted, review the quantized repository's license/attribution too, pin an immutable source revision, obtain the exact file, calculate its SHA-256, and retain the notices required for that artifact. The manifest intentionally leaves source_revision and sha256 null until those exact files are verified.

## Prompt templates

The runtime must read the chat template from the verified GGUF metadata (or a separately verified model-specific template when metadata is missing). Do not apply a single hard-coded ChatML template to every model. Prompt formatting, stop sequences, special tokens and context behavior are tested independently for each catalog entry.

## Import and storage rules

- Model binaries are not committed to the repository.
- No model is downloaded automatically by the app.
- An import is staged to a temporary file, checked for expected size and SHA-256, and only then atomically promoted.
- A failed or interrupted import must not overwrite a previously verified model.
- Keep GGUF weights out of the 16 MiB conversation/settings Savedata area. Store them only in a supported application/user model-library location.
- A model is selectable only after file integrity, GGUF metadata, runtime compatibility and available storage checks succeed.
- The first implementation loads one model at a time and releases the previous model before loading the next.

Run manifest validation with:

```sh
python3 tools/validate-model-manifest.py
python3 -m unittest discover -s tests -p 'test_model_manifest.py'
```

A valid manifest means the metadata is internally consistent. It does not prove that the model file has been downloaded, that its quantization is supported by the PS4 build, or that it runs acceptably on console hardware.
