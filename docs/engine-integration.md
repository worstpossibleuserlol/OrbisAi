# Native inference integration

## Upstream engine and target build

The native engine uses the llama.cpp source submodule pinned at 786da85942d22520a5384a7a8f447422a6b4994e. The OrbisAI CMake wrapper is in engine/CMakeLists.txt and its CPU-first options profile is in cmake/orbis-llama-options.cmake.

The managed/native ABI is declared in include/orbisai/native_inference.h and implemented in engine/native/llama_backend.cpp. The ABI version is 2 and includes engine lifecycle, local GGUF loading, model metadata/architecture, chat formatting, bounded generation and cancellation/streaming capabilities.

## CI-validated native build

The final PS4 package workflow completed the following steps successfully on release commit f08143c5204029c401c1dda4a047bf5ec5e7564f:

1. Downloaded and checksum-verified the pinned OpenOrbis LLVM 18 toolchain.
2. Configured and cross-compiled the pinned llama.cpp/ggml dependencies.
3. Built the OrbisAI native inference bridge.
4. Linked and converted the native module to liborbisai_native.prx.
5. Published the generated PRX to the isolated native-artifact branch.
6. Included the native PRX in the unsigned OrbisAI_2.0.0.pkg package.

The final package workflow's managed-app, native-PRX and package-assembly jobs all passed (run 46233525375).

## Real-model host smoke test

The release validation workflow downloaded the three exact GGUF files from immutable revisions and checked their expected byte sizes and SHA-256 values. It then built the host llama.cpp smoke executable and, for each model, loaded the real file, formatted a system/user conversation from the embedded chat template, generated non-empty output, exercised streaming cancellation/reset and unloaded the model.

The models exercised were the llama architecture (SmolLM2/Orbis Nano), qwen3 (Qwen3/Orbis Lite) and qwen2 (Qwen2.5/Orbis Plus). All three passed the host smoke test in validation run 46233525335.

This is real-model inference on the CI host. It does not establish PS4 model memory use, speed or runtime compatibility.

## Remaining target-console validation

1. Load the packaged PRX from the OrbisGL/Mono application on the declared PS4 firmware.
2. Verify all managed P/Invoke declarations resolve and match the native ABI on hardware.
3. Load each exact GGUF file from a supported PS4-visible location.
4. Verify embedded chat-template behavior, streaming, cancellation and clean unload on the console.
5. Measure peak memory, model-load time, token generation speed, thermals and repeated-run stability.

A successful cross-build is not proof that the target loader, Mono bridge, runtime or inference path works on a physical console.
