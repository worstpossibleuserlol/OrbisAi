# Native inference integration

## Upstream engine

The native engine uses the pinned llama.cpp submodule. The current revision is recorded by the submodule pointer. The OrbisAI CMake wrapper is in engine/CMakeLists.txt and the initial conservative CPU profile is in cmake/orbis-llama-options.cmake.

The C ABI for the managed application is declared in include/orbisai/native_inference.h and implemented in engine/native/llama_backend.cpp.

## C API surface

The bridge exposes:
- Engine create/destroy.
- Default inference options.
- GGUF model loading from a local filesystem path.
- Prompt tokenization and context evaluation.
- Sampling and response generation.
- Generation cancellation.
- Engine-ready state.

The implementation uses llama.cpp C API calls, CPU-only model loading, a bounded context, bounded output, a maximum prompt size, sampling options, and an abort callback connected to the engine's atomic cancellation flag.

The default option structure is intentionally conservative: four CPU threads, a 512-token context, up to 192 generated tokens, top-k 40, top-p 0.9, temperature 0.7, and a fixed default seed. These are defaults, not PS4 performance recommendations. They still need on-console measurement and may need adjustment.

Generation computes a budget from the remaining context capacity. It rejects a prompt that consumes the full context and avoids an unnecessary decode of the final generated token.

## Managed integration

NativeInferenceBackend.cs is compiled into the OrbisGL app only for ORBIS builds. It asks OrbisGL to load sce_module/liborbisai_native.prx and then calls the exports using P/Invoke. It checks that the local model path exists before attempting model loading.

The UI loads a GGUF file and generates responses on worker threads. Results are queued back to the app's draw loop so model loading and token generation do not block the OrbisGL render loop. Square and the Send/Stop control request cancellation.

The default model path is a suggestion only. The actual GGUF file is not in the repository, and no network download or remote fallback is used.

## Build and verification

The current CMake target orbisai_native is a static host-validation target. A successful host compile proves that this wrapper matches the pinned llama.cpp headers on the host compiler. It does not prove that the source or all upstream llama.cpp dependencies compile for Orbis OS.

Remaining target tasks:
1. Build and adapt llama.cpp/ggml dependencies with the actual OpenOrbis toolchain.
2. Resolve Orbis-specific thread, memory-mapping, filesystem, and compiler constraints.
3. Link the engine as a PS4-loadable PRX rather than a host static archive.
4. Verify the PRX export names and calling convention.
5. Verify the Mono module-load and P/Invoke path on the target firmware.
6. Load a real GGUF file on a PS4 and measure peak memory, tokens per second, load time, thermal behavior, and UI responsiveness.


## Real GGUF model integration test

CI compiles the `orbisai_model_smoke_test` program to verify that the native bridge remains buildable. It does not run model inference in CI because model weights are not stored in this repository.

With the exact three GGUF files locally available, run:

```sh
cmake -S engine -B build/llama-host -DCMAKE_BUILD_TYPE=Release
cmake --build build/llama-host --target orbisai_model_smoke_test --parallel 2
sh scripts/run-model-smoke-tests.sh /path/to/nano.gguf /path/to/qwen3.gguf /path/to/qwen2.5.gguf
```

The runner loads each actual file, verifies its expected GGUF architecture (`llama`, `qwen3`, or `qwen2`), formats a system/user conversation with the file's embedded chat template, generates a short answer, and unloads the model before testing the next file. This host check is separate from PS4 installation, PRX loading, inference and performance verification.
