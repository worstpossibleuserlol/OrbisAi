# OrbisAI v1.0.0 final release checklist

This is the single intended public release. Development branches and CI runs are not separate public product builds.

## Source and dependencies

- [x] Pin llama.cpp and OrbisGL as submodules.
- [x] Keep license/attribution notices for OrbisGL and the Ps4-UI design reference.
- [x] Add the ORBA v1 managed conversation store and portable C++ codec.
- [x] Add the PS4 Savedata adapter source.
- [x] Add the llama.cpp-backed native inference C ABI source.
- [ ] Pass the current Windows OrbisGL build and managed storage tests.
- [ ] Cross-compile llama.cpp and ggml dependencies with the OpenOrbis toolchain.
- [ ] Produce and validate liborbisai_native.prx.

## Runtime and model

- [ ] Verify the Mono bootstrap and module loading on the intended PS4 firmware.
- [ ] Verify P/Invoke export resolution from the managed application.
- [ ] Obtain the selected GGUF model and record its SHA-256 checksum.
- [ ] Confirm the exact model license and redistribution permissions.
- [ ] Measure load time, peak memory, generation speed, and UI responsiveness on hardware.
- [ ] Test cancellation and repeated model loads.

## UI and controller

- [ ] Verify 16:9 rendering and TV safe areas on hardware.
- [ ] Verify DualShock 4 navigation and all focus links.
- [ ] Verify PS4 on-screen keyboard text entry.
- [ ] Verify chat history open, rename, delete, autosave and recovery.
- [ ] Verify exit and unmount behavior.

## Packaging

- [ ] Generate 512×512 sce_sys/icon0.png from the supplied OrbisAI logo.
- [ ] Generate title metadata and param.sfo.
- [ ] Package EBOOT/Mono runtime and required native modules.
- [ ] Generate GP4 and build the unsigned PKG with the actual toolchain.
- [ ] Install and launch the PKG on the target console.
- [ ] Record firmware, GoldHEN/runtime details, model checksum, configuration, and test results.
- [ ] Confirm normal operation with networking disabled.
