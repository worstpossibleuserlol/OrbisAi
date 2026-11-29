# PS4 package assets

The supplied OrbisAI logo is embedded in the managed UI from `assets/orbisai-logo.jpg.base64`.

The launcher icon is generated from that exact logo by running:

```sh
python scripts/generate-icon0.py
```

The script creates and validates the 512×512 `package/sce_sys/icon0.png` asset.

## OrbisAI 2.0.0 package

The final package workflow is `.github/workflows/orbisai-final-package.yml`. On release commit `e09bb62c31e97b9efff846ae6a222129da8f5222`, all three jobs completed successfully:

- [Managed OrbisGL application and storage/tool regression tests](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46231851972).
- Native llama.cpp PRX cross-compilation using the pinned OpenOrbis SDK.
- Assembly of the PS4 PKG using the PS4-OpenOrbis-Mono 2.0 template and pinned LibOrbisPkg build.

**Published file:** [OrbisAI_2.0.0.pkg](https://raw.githubusercontent.com/worstpossibleuserlol/OrbisAi/orbisai-pkg-artifacts/.ci-artifacts/package/OrbisAI_2.0.0.pkg)

| Property | Value |
| --- | --- |
| File name | `OrbisAI_2.0.0.pkg` |
| Size | 85,131,264 bytes (81.19 MiB) |
| SHA-256 | `5cfdeb71aebdc02c340da82e40e8c01de92737f0b78936e48e82c11293728959` |
| Title ID | `ORBI26001` |
| Content ID | `IV0000-ORBI26001_00-ORBISAI000000000` |
| Package type | Unsigned PS4 PKG |

The package was built and published from the source commit above. CI passed the managed application and regression tests, host/model/native tests, OpenOrbis PRX cross-build and final PKG assembly. The model-pinned source commit was rebuilt and published by the package run above.

## Model files and first-run setup

The PKG does not bundle the three GGUF weights. Their immutable Hugging Face revisions, exact byte sizes and LFS SHA-256 digests are pinned in `models/manifest.json`. The external files total 1,740,859,392 bytes.

Download and verify them on a connected computer with:

```sh
python3 tools/download-models.py
python3 tools/download-models.py --verify-only
```

The downloader uses immutable revision URLs, streams to temporary files, checks exact byte size and SHA-256, then atomically promotes the verified GGUF files. It stores them under the ignored `models/downloads/` directory and does not add model binaries to Git or the PKG. Copy the verified files to a PS4-visible location supported by the target build, then import each file in Model Center.

The production importer rejects any source whose exact byte size or SHA-256 differs from the pinned catalog. GGUF architecture, `general.file_type=15` Q4_K_M metadata and embedded chat template are also checked before promotion.

## Validation scope and remaining checks

CI checks cover the manifest validator, downloader unit tests, model import regressions, portable storage/controller tests, native host tests, the PS4-configured managed application, the OpenOrbis PRX cross-build and unsigned PKG assembly. The package is not retail-signed.

CI **does** establish that the exact pinned Nano, Lite and Plus GGUF files were downloaded and passed file-size/SHA-256 verification. The native smoke job then loaded each real model with llama.cpp on an Ubuntu host, formatted its embedded chat template, generated non-empty output and unloaded it successfully ([run #46231989643](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46231989643)). This is a host-side smoke test, not a PS4-target test or a model-quality/performance benchmark.

CI does **not** establish that:

- Mono or the PRX loads on a physical PS4 or on the user's firmware.
- The unsigned PKG installs and launches on hardware, or accepts controller input.
- The three models fit within PS4 memory limits or deliver acceptable speed, thermals or stability.
- The PKG installs, launches, accepts controller input or generates model output on hardware.
- Memory use, generation speed, thermals, stability or the 1.6–2.0 GB installed-size target are acceptable on a console.

The final 2.0.0 product must not be described as fully hardware-verified until those checks pass.


## Configurable model-library folder

Model Center's full installed-model path field can point to the catalog-relative model file below any already-mounted writable directory. The app derives the root by checking the selected model's exact catalog path suffix and persists it in ORBSCFG3 runtime settings. Older ORBSCFG1/2 settings migrate to the default `/data/OrbisAI` root. Import, removal and installed-model loading all use the saved root; before loading, the app rechecks the catalog-pinned file size and SHA-256 sidecar. A custom folder must already be mounted by the console environment; automatic USB mounting is not implemented or hardware-verified.
