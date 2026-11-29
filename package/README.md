# PS4 package assets

The supplied OrbisAI logo is embedded in the managed UI from `assets/orbisai-logo.jpg.base64`.

The launcher icon is generated from that exact logo by running:

```sh
python scripts/generate-icon0.py
```

The script creates and validates the 512×512 `package/sce_sys/icon0.png` asset.

## OrbisAI 2.0.0 package

The final package workflow is `.github/workflows/orbisai-final-package.yml`. On commit `8e75b951cb19a1d2fdcfa8caece1a34de424b08c`, it completed all three jobs successfully:

- [Managed OrbisGL application and tests](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46227782670).
- Native llama.cpp PRX cross-compilation using the pinned OpenOrbis SDK.
- Assembly of the PS4 PKG using the official PS4-OpenOrbis-Mono 2.0 template and a pinned LibOrbisPkg build.

**Published file:** [OrbisAI_2.0.0.pkg](https://raw.githubusercontent.com/worstpossibleuserlol/OrbisAi/orbisai-pkg-artifacts/.ci-artifacts/package/OrbisAI_2.0.0.pkg)

| Property | Value |
| --- | --- |
| File name | `OrbisAI_2.0.0.pkg` |
| Size | 85,131,264 bytes (81.19 MiB) |
| SHA-256 | `ab42256026fc47679282471871b2a9d12beaf5e76da67adb2c2deb5da88114ea` |
| Title ID | `ORBI26001` |
| Content ID | `IV0000-ORBI26001_00-ORBISAI000000000` |
| Package type | Unsigned PS4 PKG |

The workflow checked the PKG magic/header and minimum size, then published the exact output file to the public `orbisai-pkg-artifacts` branch. This is a build artifact, not a retail-signed package. The package has not been installed or launched on a physical PS4.

## Model files and first-run setup

The package does not bundle model weights. The three GGUF files together are estimated at about 1,741 MB before application/runtime overhead:

- Orbis Nano — SmolLM2 360M Instruct, Q4_K_M.
- Orbis Lite — Qwen3 0.6B, Q4_K_M.
- Orbis Plus — Qwen2.5 1.5B Instruct, Q4_K_M.

The user must obtain the model files separately and import them through the application's model import flow. The importer checks the GGUF architecture, embedded chat-template metadata and Q4_K_M file type, calculates a SHA-256 digest for the local import, and writes an integrity sidecar. The manifest still has no pinned immutable source revisions or expected SHA-256 values, so the precise model artifacts and their redistribution terms need to be confirmed before they can be called release-verified.

## Validation scope and remaining checks

The successful CI runs establish that:

- The model manifest and regression tests pass.
- Host-side native llama.cpp bridge and cancellation tests pass.
- The PS4-configured managed application and managed storage tests compile/pass.
- The native llama.cpp PRX cross-compiles with OpenOrbis.
- The unsigned 2.0.0 PKG was assembled and its basic header/size checks pass.

They do **not** establish that:

- Any of the three real GGUF files has been loaded or run through the native model-smoke test.
- Mono or the PRX loads on the user's exact PS4 firmware.
- The PKG installs, launches, accepts controller input, or generates model output on real hardware.
- Memory use, generation speed, thermals, stability, and the proposed 1.6–2.0 GB installed-size budget are acceptable on a console.

Those checks require the exact model files and a compatible physical PS4 environment. Do not describe the 2.0.0 release as fully hardware-verified until they pass.
