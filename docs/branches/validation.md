# Validation branch — OrbisAI 2.0.0

## Ownership

This branch owns automated host tests, managed build checks, native PRX cross-build, package assembly, artifact provenance and release gates.

It does not change application behavior to make a test pass, and it never equates a host build with a physical PS4 result.

## Required automated checks

- Validate the model manifest schema, all three model IDs, safe relative paths, checksums and estimated storage total.
- Run model-manifest unit tests.
- Run portable storage codec tests.
- Run controller navigation tests.
- Build and run native cancellation/lifecycle tests against the pinned llama.cpp submodule.
- Build the managed OrbisGL application and run managed storage/settings tests.
- Build the native OpenOrbis PRX.
- Assemble and validate the unsigned PKG from managed/native outputs from the same commit.
- Record commit SHA, toolchain version, package size and SHA-256.

## Workflow policy

- Pull requests target `release/2.0.0`.
- Use path filters to avoid unnecessary full package builds for documentation-only changes.
- Keep package, managed and native outputs on their existing isolated artifact branches.
- Do not publish source workspaces or generated build directories as artifacts.
- Fail fast if dependencies, submodules, model metadata or required package inputs are missing.

## Manual PS4 release gate

CI cannot verify PS4 boot, Mono/PRX loading, DualShock 4 focus, keyboard entry, model inference, storage mount behavior, memory, thermal behavior or offline operation. Those remain explicit human-operated hardware checks with a recorded test sheet.

A green workflow is necessary but not sufficient for 2.0.0.
