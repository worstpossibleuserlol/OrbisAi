# Validation strategy

## Automated CI workflows

The automatic build path is `.github/workflows/orbisai-final-package.yml`. It runs as one coordinated pipeline:

1. Builds the managed OrbisGL application and runs the conversation/settings tests.
2. Cross-compiles the pinned llama.cpp/ggml source into `liborbisai_native.prx`.
3. Fetches the managed and native outputs, assembles the official PS4-OpenOrbis-Mono 2.0 template, generates the supplied-logo launcher icon, and creates the unsigned v1.0.0 PKG.
4. Publishes the generated PKG to the public `orbisai-pkg-artifacts` branch.

`host-validation.yml` separately runs portable conversation codec/controller tests and builds the host-native inference bridge, including the native cancellation regression test.

`orbisgl-ui-build.yml` and `orbis-prx-build.yml` remain available for manual, targeted diagnostics. They are not automatic push workflows, so a source change does not trigger duplicate UI/PRX builds in addition to the end-to-end package workflow.

## Latest verified build

On 2026-11-28, the end-to-end [OrbisAI final PS4 package run #13](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46156664093) completed successfully on commit `28e5e610ecf92a493c66fc3d233498b6f8ef80d8`. All three jobs passed:

- Managed OrbisGL application compiled and its conversation/settings test suite passed with 35 assertions.
- The pinned llama.cpp/ggml code cross-compiled and produced `liborbisai_native.prx`.
- The package job verified the Mono template, built the patched LibOrbisPkg tool, assembled the PKG, and validated the PS4 PKG header.

The separate [host validation run #141](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46156383559) also passed, including the native cancellation reset regression test.

The generated package is `OrbisAI_1.0.0.pkg` with these recorded build properties:

- Size: 85,131,264 bytes (about 81.2 MiB).
- SHA-256: `8b25f0bfd4fee2d544efe0dbe693e24323594de47d0bf6234616d505577db2da`.
- Title ID: `ORBI26001`.
- Content ID: `IV0000-ORBI26001_00-ORBISAI000000000`.
- Public output: [download OrbisAI_1.0.0.pkg](https://raw.githubusercontent.com/worstpossibleuserlol/OrbisAi/orbisai-pkg-artifacts/.ci-artifacts/package/OrbisAI_1.0.0.pkg).

The package is unsigned and the GGUF model weights are not included. A successful CI package build is not proof that the app boots or performs inference on physical PS4 hardware.

## CI workflow history

Earlier runs failed while moving generated files between jobs: one attempted checkout encountered modified tracked build outputs, and earlier artifact-branch pushes also included stale repository content. The pipeline now resets and cleans the checkout before creating isolated output branches. The subsequent end-to-end run #13 completed all jobs and published the package successfully. The earlier runner-allocation failures are historical; the latest relevant runs received runners and passed.

## Local PS4 toolchain check

After installing the OpenOrbis PS4 toolchain, set `OO_PS4_TOOLCHAIN` to its installation directory and run:

```sh
sh scripts/check-openorbis-env.sh
```

## Remaining device validation

The upstream PS4-OpenOrbis-Mono README reports testing on firmware 6.72 and 9.00; it does not establish compatibility with firmware 14.00. Do not treat a cross-compiled PRX or a correctly structured PKG as proof that Mono starts on the target firmware.

The remaining checks are installing and launching the PKG on the intended physical PS4, loading the exact local GGUF model, confirming offline operation, and recording controller, save-data, memory, token/s and thermal results.
