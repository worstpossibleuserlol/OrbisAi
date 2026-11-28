# PS4 package assets

The supplied OrbisAI logo is embedded in the managed UI from `assets/orbisai-logo.jpg.base64`.

The launcher icon is generated from that exact logo by running:

    python scripts/generate-icon0.py

The script creates and validates the 512×512 `package/sce_sys/icon0.png` asset.

## End-to-end package workflow

The single automatic release pipeline is `.github/workflows/orbisai-final-package.yml`. It:

1. Builds the OrbisGL managed application and runs the managed storage/settings tests.
2. Cross-compiles llama.cpp and ggml with the pinned OpenOrbis toolchain and creates the native inference PRX.
3. Downloads and validates the official PS4-OpenOrbis-Mono 2.0 template, then assembles its split EBOOT, runtime modules, assemblies and SCE metadata.
4. Generates the supplied-logo launcher icon and PS4 title metadata.
5. Builds a pinned LibOrbisPkg package tool with extra PlayGo chunk-hash reservation, applies the GP4 Mono directory-tree correction, and builds the unsigned PKG.
6. Publishes `OrbisAI_1.0.0.pkg` to the private `orbisai-package-output` branch when the package is below GitHub's 100 MB individual Git-file limit.

The UI-only and PRX-only workflows are retained for manual diagnostics; they do not automatically duplicate the end-to-end build on every push.

## Current status

The earlier CI attempts verified the Mono 2.0 archive download, split-layout assembly, icon generation, SDK extraction, and GP4 Mono directory-tree correction. The original bundled PkgTool then failed because its PlayGo hash reservation was too small. The end-to-end workflow now builds a pinned LibOrbisPkg with the additional reservation and uses that tool for the final package step.

**No verified final PKG exists yet.** The latest end-to-end workflow and a separate one-command runner diagnostic both failed before any runner was assigned: each job had `runner_id: 0`, an empty runner name, and zero executed steps. This is a GitHub Actions runner-allocation problem, not an error produced by the OrbisAI build commands. Check the account's Actions included-minute usage and the repository's Actions/hosted-runner policy before retrying.

The model weights are not bundled. The local GGUF still needs to be transferred to the configured PS4 model path before inference can run. The upstream Mono README documents firmware tests on 6.72 and 9.00 only; it does not establish compatibility with firmware 14.00. A real-console launch and inference test are still required.
