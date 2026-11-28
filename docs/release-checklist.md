# OrbisAI v1.0.0 final release checklist

This is the single intended public release. Development branches and CI runs are not separate public product builds.

## Source and dependencies

- [x] Pin llama.cpp and OrbisGL as submodules.
- [x] Keep license/attribution notices for OrbisGL and the Ps4-UI design reference.
- [x] Add the ORBA v1 managed conversation store and portable C++ codec.
- [x] Add the PS4 Savedata adapter source.
- [x] Add local runtime settings storage and validation.
- [x] Add the llama.cpp-backed native inference C ABI.
- [x] Compile the managed OrbisGL application with the PS4 `ORBIS` build symbols in CI.
- [x] Pass managed conversation/settings tests (35 assertions).
- [x] Cross-compile llama.cpp and ggml dependencies with the OpenOrbis toolchain.
- [x] Produce `liborbisai_native.prx` and check its exported C ABI symbols.
- [x] Generate and validate the 512×512 `sce_sys/icon0.png` from the supplied logo.

## Runtime and model

- [ ] Verify the Mono bootstrap and PRX module loading on the intended PS4 firmware.
- [ ] Verify P/Invoke export resolution from the managed application.
- [ ] Obtain the selected GGUF model and record its SHA-256 checksum.
- [ ] Confirm the exact model license and redistribution permissions.
- [ ] Load the GGUF file on the PS4 and complete repeated inference tests.
- [ ] Measure load time, peak memory, generation speed, and UI responsiveness on hardware.
- [ ] Test cancellation, repeated model loads, and clean shutdown.

## UI and controller

- [x] Implement 16:9 OrbisGL screens for chat, history, models, settings, about and exit.
- [x] Implement controller focus links and PS4 text-box/on-screen-keyboard path in the managed app.
- [x] Implement history search, open, rename, delete and autosave in the managed UI.
- [ ] Verify rendering, TV safe areas, DualShock 4 navigation and OSK text entry on hardware.
- [ ] Verify chat history open, rename, delete, autosave and power-loss recovery on PS4 Savedata.
- [ ] Verify cancellation and application exit/unmount behavior on hardware.

## Packaging

- [x] Generate the package launcher icon.
- [x] Add automatic download, archive validation and split-layout assembly of the official PS4-OpenOrbis-Mono 2.0 template.
- [x] Generate title metadata and `param.sfo` in the packaging job.
- [x] Stage EBOOT/Mono runtime, managed assemblies and native PRX in the packaging job.
- [x] Generate and patch the GP4 Mono directory tree.
- [ ] Complete the end-to-end PKG build with the patched PlayGo chunk-hash reservation tool and publish it to the private output branch.
- [ ] Install and launch the PKG on the target console.
- [ ] Record firmware, GoldHEN/runtime details, model checksum, configuration, and test results.
- [ ] Confirm normal operation with networking disabled.

Do not publish v1.0.0 until all required target-console and package checks pass.
