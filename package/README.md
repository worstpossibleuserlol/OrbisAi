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

The package was built and published from the source commit above. CI passed the managed application and regression tests, host/model/native tests, OpenOrbis PRX cross-build and final PKG assembly. Later model-pin and importer changes require a fresh release build before a refreshed PKG can be called final.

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

CI does **not** establish that:

- The three real GGUF files have been downloaded and loaded by llama.cpp.
- Native model-smoke tests pass with the real pinned weights.
- Mono or the PRX loads on a physical PS4 or on the user's firmware.
- The PKG installs, launches, accepts controller input or generates model output on hardware.
- Memory use, generation speed, thermals, stability or the 1.6–2.0 GB installed-size target are acceptable on a console.

The final 2.0.0 product must not be described as fully hardware-verified until those checks pass.
