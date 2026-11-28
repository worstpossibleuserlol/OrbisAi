# Host-side tests

## Portable C++ tests

Run:

    sh scripts/run-storage-tests.sh
    sh scripts/run-controller-tests.sh

These use a C++17 compiler and cover the ORBA conversation codec and controller-state mapping.

## Managed C# tests

The Windows workflow builds and runs tests from tests/OrbisAI.Storage.Tests.csproj. The suite covers:

- ORBA magic/version and conversation round trips.
- Strict UTF-8 including multilingual content and emoji.
- Title and message limits.
- Corrupt-record reporting and interrupted conversation-save recovery.
- Conversation rename and deletion.
- Default runtime settings and saved settings round trips.
- Runtime-setting validation and interrupted settings-write recovery.
- Malformed settings rejection.

## Inference bridge

The host workflow configures and compiles the llama.cpp-backed native inference C ABI against the pinned llama.cpp revision. It does not load a real GGUF or measure generation quality/performance.

Passing host tests do not validate Orbis filesystem operations, graphics, controller hardware, package installation, PS4 memory pressure, firmware compatibility, or on-console model inference.
