# OrbisAI 2.0.0 — single bundled PS4 package

## Package contents

The deliverable is **one unsigned PS4 application PKG** named OrbisAI_2.0.0.pkg. It contains:

- OrbisAI's 16:9 OrbisGL application and UI assets.
- The PS4-OpenOrbis-Mono runtime files required by the launcher.
- The native llama.cpp inference PRX.
- Orbis Nano, Orbis Lite and Orbis Plus GGUF weight files.

All three GGUF weights are installed inside the same application at:

- /app0/models/nano/SmolLM2-360M-Instruct-Q4_K_M.gguf
- /app0/models/lite/Qwen_Qwen3-0.6B-Q4_K_M.gguf
- /app0/models/plus/Qwen2.5-1.5B-Instruct-Q4_K_M.gguf

Their exact combined weight size is 1,740,859,392 bytes (about 1.62 GiB), before the managed app, native PRX, Mono runtime and package metadata. The final package must remain below 2 GiB to fit the GitHub Release asset limit.

## No separate model installation

The app project does not compile the model importer. On a fresh launch OrbisAI starts the default bundled assistant, Orbis Nano. Model Center lets the user select Nano, Lite or Plus and load the selection directly from /app0/models. Only one model is kept resident in memory at a time. There is no model file picker, model import, model removal, model copy operation or console-side model download.

Conversation archive import/export is separate and only handles the user's chat history.

## Reproducible package build

The final workflow is .github/workflows/orbisai-final-package.yml. It:

1. Builds the PS4-configured managed application and runs managed regression tests.
2. Cross-compiles the native llama.cpp PRX with the pinned OpenOrbis SDK.
3. Downloads the three immutable GGUF artifacts from pinned Hugging Face revisions.
4. Checks each exact file's byte size and SHA-256.
5. Independently rechecks every model and stages it under the package's /app0/models tree.
6. Creates the PS4 PKG, checks its header and size, and computes its SHA-256.
7. Publishes the large PKG as a GitHub Release asset instead of committing it to Git or using the smaller Actions-artifact storage quota.

The model binaries are never committed to source-control history. The build-time downloader is not part of the PS4 application's first-run experience.

## Model identities

| Assistant | Source model | Architecture | Quantization | File size |
|---|---|---|---|---:|
| Orbis Nano | SmolLM2 360M Instruct | llama | Q4_K_M | 270,590,560 bytes |
| Orbis Lite | Qwen3 0.6B | qwen3 | Q4_K_M | 484,220,320 bytes |
| Orbis Plus | Qwen2.5 1.5B Instruct | qwen2 | Q4_K_M | 986,048,512 bytes |

The immutable revisions, filenames, SHA-256 hashes, model cards and license sources are pinned in models/manifest.json. The upstream model cards report Apache-2.0; retain attribution and notices with redistributed model files.

## Validation boundaries

Host CI can verify model downloads and hashes, build the managed application, run managed/native tests, cross-compile the PRX and assemble the PKG. Host-side llama.cpp smoke tests previously loaded the real GGUF files, applied their embedded chat templates, generated output, exercised cancellation/reset and unloaded them.

CI cannot prove that a physical PS4 installs and launches the package, that Mono and the PRX load on a specific firmware, or that all three models fit and perform acceptably on the console. Peak memory, generation speed, thermals, controller behavior and stability must be measured on physical hardware. The PKG is unsigned and is not a retail-signed Sony release.
