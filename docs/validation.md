# Validation strategy

## Automated host and cross-build checks

The active branch uses three GitHub Actions workflows:

1. `host-validation.yml` verifies the pinned llama.cpp submodule, validates the offline model manifest, runs the portable C++ conversation codec and controller-state tests, and builds the native llama.cpp bridge on Ubuntu.
2. `orbisgl-ui-build.yml` restores the .NET Framework 4.5 targeting pack, applies the pinned ImageSharp compatibility patch, verifies the Mono entrypoint, compiles the OrbisGL managed application with the PS4 `ORBIS` symbols, and builds/runs the managed conversation and settings tests.
3. `orbis-prx-build.yml` installs the pinned OpenOrbis SDK and LLVM 18, cross-compiles llama.cpp and ggml, creates `liborbisai_native.prx`, and checks the exported native engine symbols.

The latest completed UI validation for the source before the native mutex-only change passed, including **35 managed storage/settings assertions** and launcher-icon generation. The OpenOrbis PRX pipeline has also completed successfully on an earlier native source revision; a rebuild is running after the latest lifecycle fix.

A successful host build proves compilation on the CI runner. A successful OpenOrbis PRX build proves cross-compilation and module generation. Neither proves that the module loads under the target Mono runtime, that the model can be loaded, or that inference performs correctly on a physical PS4.

## Local PS4 toolchain check

After installing the OpenOrbis PS4 toolchain, set `OO_PS4_TOOLCHAIN` to its installation directory and run:

```sh
sh scripts/check-openorbis-env.sh
```

## Remaining device validation

A final package needs a locally supplied compatible PS4-OpenOrbis-Mono template:

```sh
export OO_PS4_TOOLCHAIN=/path/to/openorbis/toolchain
export MONO_TEMPLATE_DIR=/path/to/ps4-openorbis-mono-template
bash scripts/package-orbisai.sh
```

The packaging script validates the generated unsigned PKG. This has not yet been run in the current environment because the Mono template is not present in the repository or workspace. The upstream Mono README reports testing on firmware 6.72 and 9.00; no compatibility claim is made for firmware 14.00.

The final validation step remains installing and launching the PKG on the intended physical PS4, loading the exact local GGUF model, confirming offline operation, and recording controller, save-data, memory, token/s and thermal results.
