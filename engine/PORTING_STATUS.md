# Orbis porting status

## Integrated

- [x] Pin upstream llama.cpp as a Git submodule.
- [x] Add a CPU-first CMake option profile.
- [x] Disable optional network/server/tool features in the profile.
- [x] Disable automatic host-CPU feature detection for cross-compilation.

## Not yet verified

- [ ] Configure llama.cpp with the installed OpenOrbis toolchain.
- [ ] Resolve any missing libc, pthread, mmap, filesystem, or compiler interfaces.
- [ ] Build the static llama and ggml libraries for Orbis.
- [ ] Link a minimal Orbis executable against the libraries.
- [ ] Load a real GGUF model on a PS4.
- [ ] Measure model-load time, peak memory, token/s, and UI responsiveness on hardware.

Do not mark any item complete without a saved build log or console test result.
