# Validation strategy

## Automated CI workflows

The automatic release path is `.github/workflows/orbisai-final-package.yml`. It runs as one coordinated pipeline:

1. Builds the managed OrbisGL application and runs its conversation/settings tests.
2. Cross-compiles the pinned llama.cpp/ggml source into `liborbisai_native.prx`.
3. Fetches the verified managed and native outputs, assembles the official PS4-OpenOrbis-Mono 2.0 template, generates the launcher icon, and creates the unsigned v1.0.0 PKG.
4. Publishes the generated PKG to the public `orbisai-pkg-artifacts` branch if it fits GitHub's regular Git file-size limit. Because the repository is public, this artifact branch is public too.

`host-validation.yml` separately runs the portable conversation codec/controller tests and builds the host-native inference bridge when engine or portable-test sources change.

`orbisgl-ui-build.yml` and `orbis-prx-build.yml` remain available for manual, targeted diagnostics. They are not automatic push workflows, so a source change does not trigger duplicate UI/PRX builds in addition to the end-to-end package workflow.

## Verified build components

The managed application and its 35 storage/settings assertions passed in earlier UI CI runs. The native OpenOrbis cross-build also passed after the native lifecycle mutex fix and produced the PRX. The Mono 2.0 archive was downloaded, verified and assembled successfully. The supplied-logo icon was generated successfully, and the GP4 Mono directory-tree correction passed during package staging.

The original bundled PkgTool failed on its PlayGo chunk-hash reservation. The end-to-end workflow now builds a pinned LibOrbisPkg with extra reservation space and selects that binary for package creation. That corrected package-builder step has not yet completed successfully.

## Current CI runner blocker

A minimal workflow containing only `echo` and `uname` was added temporarily and then removed after testing. It failed exactly like the package jobs: `runner_id: 0`, no runner name, and an empty `steps` array. This confirms the most recent failures occur before the runner executes any workflow command. The GitHub status page reported Actions operational at the time checked; verify the account's included Actions minutes and repository/organization hosted-runner permissions before retrying.

GitHub's billing documentation explains that private repositories consume plan-dependent included minutes and that additional usage is governed by account billing settings: https://docs.github.com/en/actions/concepts/billing-and-usage.

## Local PS4 toolchain check

After installing the OpenOrbis PS4 toolchain, set `OO_PS4_TOOLCHAIN` to its installation directory and run:

```sh
sh scripts/check-openorbis-env.sh
```

## Remaining device validation

The upstream PS4-OpenOrbis-Mono README reports testing on firmware 6.72 and 9.00; it does not establish compatibility with firmware 14.00. Do not treat a cross-compiled PRX or a correctly structured PKG as proof that Mono starts on the target firmware.

The final checks are installing and launching the PKG on the intended physical PS4, loading the exact local GGUF model, confirming offline operation, and recording controller, save-data, memory, token/s and thermal results.
