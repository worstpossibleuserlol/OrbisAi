# Orbis porting status

## Cross-build validated

- [x] Pin upstream llama.cpp as a Git submodule.
- [x] Add a CPU-first CMake option profile.
- [x] Disable optional network/server/tool features in the profile.
- [x] Disable automatic host-CPU feature detection for cross-compilation.
- [x] Configure the pinned llama.cpp revision with the OpenOrbis toolchain in GitHub Actions.
- [x] Build the static llama and ggml dependencies for Orbis.
- [x] Compile the OrbisAI native inference C ABI.
- [x] Link and convert the native inference module to a PS4 PRX.
- [x] Verify the exported `orbisai_engine_create/load_model/generate/cancel/is_ready` symbols in the build log.

The PRX build is automated by `.github/workflows/orbis-prx-build.yml`. A successful run confirms that the cross-compilation and PRX-generation steps completed with the pinned OpenOrbis SDK. The generated module is committed to `package/sce_module/liborbisai_native.prx`.

## Still requires real-console validation

- [ ] Load the PRX from the OrbisGL/Mono application on the target firmware.
- [ ] Verify managed P/Invoke resolves every exported function.
- [ ] Load the exact SmolLM2 GGUF file from PS4 storage.
- [ ] Verify tokenizer/template behavior and repeat inference.
- [ ] Verify generation cancellation and clean module shutdown.
- [ ] Measure model-load time, peak memory, tokens/s, and UI responsiveness on hardware.
- [ ] Validate thermal behavior and repeated model loads.

A cross-compiled PRX is not evidence that the PS4 loader, Mono bridge, model, or runtime behavior works on a physical console. Keep those items unchecked until device logs exist.
