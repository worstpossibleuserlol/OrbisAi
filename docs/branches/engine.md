# Engine branch — OrbisAI 2.0.0

## Ownership

This branch owns the native llama.cpp integration and the stable C ABI in `include/orbisai/native_inference.h`. It does not own the C# screen flow, conversation persistence, model catalog UI or packaging metadata.

## Existing baseline

- llama.cpp is pinned as a submodule under `third_party/llama.cpp`.
- `engine/native/llama_backend.cpp` implements create, destroy, load, generate, cancellation reset/cancel and readiness calls.
- `include/orbisai/native_inference.h` is the managed/native contract.
- `engine/CMakeLists.txt` builds the native bridge and a cancellation regression target.
- The current public generation API accepts one formatted prompt and returns a completed response into a fixed output buffer. It is not token-by-token streaming yet.

## 2.0.0 work

1. Re-audit the pinned llama.cpp API and the OpenOrbis compiler/toolchain assumptions.
2. Add token streaming through a bounded callback or pollable event interface while preserving the current C ABI where practical.
3. Add explicit unload/release semantics and define behavior for load failure, repeated load and shutdown.
4. Confirm tokenizer and chat-template metadata access for SmolLM2, Qwen3 and Qwen2.5 candidates.
5. Keep CPU inference as the baseline; GPU layers remain disabled until a real PS4 path is demonstrated.
6. Improve native diagnostics without exposing secrets or dumping prompts by default.
7. Add host regression tests for cancellation races, output capacity, invalid paths/options, repeated load and destroy.
8. Cross-compile the PRX from a clean checkout and record its source commit, toolchain version and SHA-256.

## Required invariants

- No network calls in the inference path.
- No more than one model/context per active application engine in the initial design.
- Never free a model/context while generation is running.
- Cancellation must be observable during prompt evaluation and token generation.
- Every output buffer is bounded and NUL termination is handled safely.
- Errors are returned to the managed layer; no silent failure.
- Engine source updates are deliberate, pinned and reviewed.

## Acceptance criteria

- Host engine and cancellation tests pass.
- Native ABI contract tests cover all public entry points.
- OpenOrbis cross-build succeeds from a clean checkout.
- Exported symbols match the managed P/Invoke declarations.
- Actual PS4 PRX load and model inference are recorded separately; CI success does not mark them passed.

## Non-goals

No user interface code, app-side model downloader, remote inference service, or speculative GPU acceleration belongs here.
