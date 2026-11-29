# Model catalog branch — OrbisAI 2.0.0

## Ownership

This branch owns the catalog and safe installation lifecycle for local GGUF model assets. Its public assistant identities are Orbis Nano, Orbis Lite and Orbis Plus. The UI displays those names; technical details retain the original base-model names and artifact attribution.

## Current 2.0.0 catalog

| Assistant | Base model | Quantization | Estimated size |
|---|---|---|---:|
| Orbis Nano | SmolLM2 360M Instruct | Q4_K_M | 271 MB |
| Orbis Lite | Qwen3 0.6B | Q4_0 | 469 MB |
| Orbis Plus | Qwen2.5 1.5B Instruct | Q4_K_M | 986 MB |

The current estimates total 1,726 MB for weights alone. This does not include the app, runtime, cache, temporary import space or backups, so a 2,000 MB whole-install ceiling is not demonstrated yet.

## Existing baseline and changes

- `models/manifest.json` now uses schema v2 and contains all three candidates.
- `tools/validate-model-manifest.py` checks unique IDs/names/paths, path traversal, format, offline policy, size totals and optional source revision/checksum syntax.
- `tests/test_model_manifest.py` covers valid and invalid catalog entries.
- `models/README.md` documents attribution checks, model-specific templates and import constraints.
- `models/import/README.md` specifies staged import and atomic promotion.

The model binaries are intentionally not stored in Git. The catalog currently has null immutable source revisions and null SHA-256 values because the exact artifact files have not been acquired and verified. Each status remains `candidate-unverified`.

## Required engineering work

1. Pin exact GGUF artifact commits or immutable releases.
2. Review the license/attribution of each base model and each quantized conversion separately.
3. Acquire exact files in a controlled test environment and calculate their actual byte sizes and SHA-256.
4. Verify architecture, tokenizer, special tokens, embedded chat template, context metadata and supported quantization types.
5. Implement local file selection/import into a supported model-library location; no automatic download.
6. Stage, verify and atomically promote imported files without damaging an existing working model.
7. Connect the catalog to the runtime selector and mark a model available only after file/runtime validation.
8. Run separate PS4 load/inference/resource tests for all three model files.

## Acceptance criteria

- Catalog validator and unit tests pass.
- All entries have reviewed source/license attribution before distribution.
- Each installed file matches exact expected identity and SHA-256.
- A truncated, wrong-model, unsupported or corrupt file is rejected.
- Interrupted import cannot replace a known-good model.
- Missing/free-space and storage-permission errors are recoverable.
- No model requires network access after the user has installed the file.
- Model Ready status is based on real validation rather than catalog presence.
