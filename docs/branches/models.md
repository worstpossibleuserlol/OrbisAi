# Bundled model catalog — OrbisAI 2.0.0

## Ownership

This branch owns the catalog, model source attribution, immutable artifact pins and integrity policy for the three assistants: Orbis Nano, Orbis Lite and Orbis Plus.

## Included model catalog

| Assistant | Base model | GGUF architecture | Quantization | Exact file size |
|---|---|---|---|---:|
| Orbis Nano | SmolLM2 360M Instruct | llama | Q4_K_M | 270,590,560 bytes |
| Orbis Lite | Qwen3 0.6B | qwen3 | Q4_K_M | 484,220,320 bytes |
| Orbis Plus | Qwen2.5 1.5B Instruct | qwen2 | Q4_K_M | 986,048,512 bytes |

The exact filenames, immutable source revisions, SHA-256 digests, model cards and license sources are recorded in models/manifest.json. The weights total 1,740,859,392 bytes.

## Single-package lifecycle

- Model binaries are not committed to Git history.
- The release workflow downloads the exact immutable GGUF artifacts during the build and checks pinned byte sizes and SHA-256 values.
- The package builder independently rechecks the files and copies them to the catalog paths under /app0/models.
- The final PS4 PKG contains the managed app, native PRX, runtime assets and all three GGUF files together.
- The user-facing app contains no model-import, model-copy or model-download feature. It selects one bundled model and loads it directly from package storage.
- The runtime rechecks the model's file size and SHA-256 on a background worker before native loading. The native engine verifies the loaded architecture and uses the GGUF's embedded chat template.
- Only one model is kept resident in inference memory at a time.

## Build-time downloader

tools/download-models.py is a developer/CI packaging helper. It does not run on the PS4 and is not part of the app's first-run flow. Use it on a connected development computer to retrieve and verify the exact pinned model files.

## Validation status

The exact three artifacts passed host-side llama.cpp load, template-formatting, generation, cancellation/reset and unload smoke tests. This is not physical-PS4 validation.

## Remaining target-console checks

1. Install and launch the bundled PKG on the declared firmware.
2. Verify that the app can read all three model files from /app0/models.
3. Load, switch and unload each model while keeping only one resident.
4. Measure peak memory, model load time, generation speed, thermals and repeated-run stability.
5. Verify generation, cancellation, clean exit and saved conversation behavior with the bundled models.

Do not label a model PS4-ready until those hardware checks have passing evidence.
