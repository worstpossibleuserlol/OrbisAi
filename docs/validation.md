# Validation strategy

## Automated host and cross-build checks

The active branch uses three GitHub Actions workflows:

1. `host-validation.yml` verifies the pinned llama.cpp submodule, validates the offline model manifest, runs the portable C++ conversation codec and controller-state tests, and builds the native llama.cpp bridge on Ubuntu.
2. `orbisgl-ui-build.yml` restores the .NET Framework 4.5 targeting pack, applies the pinned ImageSharp compatibility patch, verifies the Mono entrypoint, compiles the OrbisGL managed application with the PS4 `ORBIS` symbols, and builds/runs the managed conversation and settings tests.
3. `orbis-prx-build.yml` installs the pinned OpenOrbis SDK and LLVM 18, cross-compiles llama.cpp and ggml, creates `liborbisai_native.prx`, and checks the exported native engine symbols.

The managed UI pipeline passed and the storage/settings tests reported **35 assertions** on the current implementation before subsequent packaging-only changes. The OpenOrbis PRX pipeline also completed successfully after the native lifecycle fix and its output is preserved on the private build-output branch. Later push-triggered jobs failed before a runner was assigned, so those failures did not execute the current source.

A successful host build proves compilation on the CI runner. A successful OpenOrbis PRX build proves cross-compilation and module generation. Neither proves that the module loads under the target Mono runtime, that the model can be loaded, or that inference performs correctly on a physical PS4.

## Local PS4 toolchain check

After installing the OpenOrbis PS4 toolchain, set `OO_PS4_TOOLCHAIN` to its installation directory and run:

```sh
sh scripts/check-openorbis-env.sh
```

## Remaining device validation

The packaging workflow automatically downloads the official PS4-OpenOrbis-Mono 2.0 template and the pinned OpenOrbis SDK. It assembles the split template into the expected package layout, then uses a pinned LibOrbisPkg build with additional PlayGo chunk-hash reservation. The first PKG attempt reached the package builder but failed on the bundled tool's undersized hash reservation. The patched tool is now configured in CI, but its next package build has not yet executed because GitHub failed the queued jobs before runner assignment.

The upstream Mono README reports testing on firmware 6.72 and 9.00; no compatibility claim is made for firmware 14.00.

The final validation step remains installing and launching the PKG on the intended physical PS4, loading the exact local GGUF model, confirming offline operation, and recording controller, save-data, memory, token/s and thermal results.
