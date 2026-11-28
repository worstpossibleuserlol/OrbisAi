# Release checklist

- [ ] Pin and verify the llama.cpp submodule revision.
- [ ] Build the engine with the actual OpenOrbis toolchain.
- [ ] Package the selected GGUF model locally; do not fetch it at runtime.
- [ ] Record the model file SHA-256 and preserve its license notice.
- [ ] Check package size and available application memory.
- [ ] Test controller navigation, cancellation, and local conversation recovery.
- [ ] Measure model-load time, peak memory, tokens per second, and render responsiveness on PS4 hardware.
- [ ] Confirm the app makes no network connections at runtime.
- [ ] Publish only after real-console tests pass.
