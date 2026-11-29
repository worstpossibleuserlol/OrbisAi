# Model catalog branch — OrbisAI 2.0.0

## Ownership

This branch owns the local GGUF catalog, source attribution, integrity rules and safe model-import lifecycle. The user-facing assistant identities are Orbis Nano, Orbis Lite and Orbis Plus.

The source of truth is models/manifest.json. The managed catalog in app/OrbisAI.UI/ModelCatalog.cs mirrors its model identity, architecture, quantization, pinned revision, checksum, filename and byte-size values. Update both together and keep the manifest validator and importer tests in sync.

## Integrated 2.0.0 catalog

| Assistant | Base model | GGUF architecture | Quantization | Exact file size |
|---|---|---|---|---:|
| Orbis Nano | SmolLM2 360M Instruct | llama | Q4_K_M | 270,590,560 bytes |
| Orbis Lite | Qwen3 0.6B | qwen3 | Q4_K_M | 484,220,320 bytes |
| Orbis Plus | Qwen2.5 1.5B Instruct | qwen2 | Q4_K_M | 986,048,512 bytes |

All three entries use GGUF file type 15. Exact filenames, immutable source revisions, SHA-256 digests, upstream model cards and license sources are recorded in models/manifest.json. The model-weight total is 1,740,859,392 bytes (about 1,741 decimal MB). This is the weight total only; it does not prove the complete installed-size budget.

## Implemented and CI-verified

- Schema-v2 manifest validation checks unique IDs/names/paths, path traversal, format, offline policy, size totals and source-revision/checksum syntax.
- The connected-computer downloader uses immutable source revisions, streams files to temporary paths, verifies exact byte size and SHA-256, then atomically promotes verified GGUF files.
- The managed importer checks the expected model identity, file size, SHA-256, GGUF metadata, architecture, quantization/file type and embedded chat-template metadata before a model is marked available.
- Imports are staged so an interrupted or invalid file cannot replace a known-good installed model.
- The model-library root is configurable and persisted in versioned runtime settings. Import, removal and load resolve through that root and re-check the catalog-pinned integrity sidecar.
- Model binaries remain external downloads. They are not committed to Git and are not bundled in OrbisAI_2.0.0.pkg.
- Release validation downloaded all three exact model artifacts, re-verified their sizes and SHA-256 values, then loaded each real model with the host llama.cpp smoke test. The test formatted its embedded chat template, generated non-empty output, exercised cancellation/reset and unloaded each model successfully (validation run 46233525335).

## Current status

<badge>Source-pinned and host-tested</badge>

The catalog, importer, downloader and host inference paths are validated by CI. This is not proof that the models fit, load or perform acceptably on a physical PS4.

## Remaining target-console checks

1. Import each verified model from storage actually mounted by the target console.
2. Load and unload each model on the declared firmware, with only one model resident at a time.
3. Measure peak memory, load time, generation speed, thermals and repeated-run stability.
4. Verify cancellation, switching and clean shutdown on the target runtime.
5. Measure app, model, cache, staging and backup space before approving a complete installed-size budget.

Do not label a model PS4-ready until those hardware checks have passing evidence.
