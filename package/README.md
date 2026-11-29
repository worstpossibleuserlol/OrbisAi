# PS4 package assets

The supplied OrbisAI logo is embedded in the managed UI from `assets/orbisai-logo.jpg.base64`.

The launcher icon is generated from that exact logo by running:

```sh
python scripts/generate-icon0.py
```

The script creates and validates the 512×512 `package/sce_sys/icon0.png` asset.

## OrbisAI 2.0.0 package

The final package workflow is `.github/workflows/orbisai-final-package.yml`. On release commit `ea3a3a09e76e3ad169684b873bf6e4fb8f394fca`, all three jobs completed successfully:

- [Managed OrbisGL application and storage/tool regression tests](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46229841750).
- Native llama.cpp PRX cross-compilation using the pinned OpenOrbis SDK.
- Assembly of the PS4 PKG using the PS4-OpenOrbis-Mono 2.0 template and pinned LibOrbisPkg build.

**Published file:** [OrbisAI_2.0.0.pkg](https://raw.githubusercontent.com/worstpossibleuserlol/OrbisAi/orbisai-pkg-artifacts/.ci-artifacts/package/OrbisAI_2.0.0.pkg)

| Property | Value |
| --- | --- |
| File name | `OrbisAI_2.0.0.pkg` |
| Size | 85,131,264 bytes (81.19 MiB) |
| SHA-256 | `58baaf6a3857f7f6c8acb9a5a988352777b8d8c3fe708aa5e7a087217161fb3e` |
| Title ID | `ORBI26001` |
| Content ID | `IV0000-ORBI26001_00-ORBISAI000000000` |
| Package type | Unsigned PS4 PKG |

The release branch also integrates the local Storage Center (ORBA import/export), offline Tools page, Diagnostics page and persisted selected-model preference. The published package was rebuilt from the final source commit named above. The managed storage/tool regression suite, host/model/native validation, PS4-configured app compilation, OpenOrbis PRX cross-build and final PKG assembly all passed.

## Model files and first-run setup

The package does not bundle model weights. The three catalog GGUF files together are estimated at about 1,741 MB before app/runtime overhead:

- Orbis Nano — SmolLM2 360M Instruct, Q4_K_M.
- Orbis Lite — Qwen3 0.6B, Q4_K_M.
- Orbis Plus — Qwen2.5 1.5B Instruct, Q4_K_M.

The user must obtain each model file separately and import it through Model Center. The importer checks GGUF architecture, embedded chat-template metadata and Q4_K_M file type, calculates a SHA-256 digest for the local import and writes an integrity sidecar. The manifest does not pin immutable source revisions or expected SHA-256 values; exact source artifacts and redistribution terms must be confirmed before model files can be called release-verified.

## Validation scope and remaining checks

CI checks cover model manifest/import tests, portable storage/controller tests, native host tests, the PS4-configured managed application, the OpenOrbis PRX cross-build and unsigned PKG assembly. The package is not signed for retail distribution.

CI does **not** establish that:

- Any of the three real GGUF files was loaded or run through the native model-smoke test.
- Mono or the PRX loads on a physical PS4 or the user's firmware.
- The PKG installs, launches, accepts controller input or generates model output on hardware.
- Memory use, generation speed, thermals, stability or the proposed 1.6–2.0 GB installed-size target are acceptable on a console.

The final 2.0.0 product must not be described as fully hardware-verified until those checks pass.
