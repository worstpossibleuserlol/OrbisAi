# Runtime branch — OrbisAI 2.0.0

## Ownership

This branch owns the managed runtime coordinator between OrbisGL, the model catalog and native inference. It owns model lifecycle, generation work scheduling, status transitions, cancellation, diagnostics and runtime setting validation.

It does not own the llama.cpp internals, persistent conversation file format or screen layout.

## Existing baseline

- `NativeInferenceBackend.cs` currently loads `liborbisai_native.prx`, calls the C ABI and passes a fully formatted prompt.
- `RuntimeSettingsStore.cs` validates and persists CPU thread count, context size, output limit, temperature and top-p.
- The application has a background inference thread and a UI action queue.
- Native generation currently returns a completed bounded buffer, not streaming chunks.
- Runtime settings do not yet choose between the three 2.0.0 model identities.

## 2.0.0 work

1. Introduce a single runtime coordinator that serializes model and generation lifecycle operations.
2. Add explicit states: unavailable, idle, validating, loading, ready, generating, stopping, unloading and failed.
3. Support three catalog identities while keeping only one model loaded at once.
4. Switch models with cancel → wait → unload → validate next file → load → ready.
5. Keep all native calls off the UI thread and marshal status/chunks onto the UI queue.
6. Add model-specific prompt-template handling from GGUF metadata.
7. Add load progress where the engine can report it; never fabricate percentage progress.
8. Record load/generation durations, error codes and resource counters where available.
9. Persist model selection and settings safely; validate settings before allocation.
10. Ensure exit and screen transitions cannot leave an inference worker or native handle alive.

## Required invariants

- Exactly one active generation per engine handle.
- Exactly one loaded model in the initial release.
- Stop is idempotent and responsive.
- A failed model load returns to a recoverable idle/failed state.
- Switching never deletes or overwrites model files.
- UI state reflects confirmed runtime state.
- Local inference never falls back to a server.

## Acceptance criteria

Managed tests cover every state transition, model switch success/failure, cancel/reset, disposal during active work and settings validation. A PS4 validation record separately demonstrates PRX loading and inference on hardware.
