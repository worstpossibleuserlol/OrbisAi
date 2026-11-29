# Runtime branch — OrbisAI 2.0.0

## Ownership

This branch owns the managed/native lifecycle between OrbisGL, the model catalog and the local inference engine. It coordinates model selection, load/unload, generation, cancellation, runtime settings, diagnostics and shutdown.

It does not own llama.cpp internals, conversation persistence or screen layout.

## Integrated implementation

- NativeInferenceBackend uses the version-2 native ABI, checks the required capability flags and loads the packaged liborbisai_native.prx through the OrbisGL module loader.
- The backend exposes local model loading, model-architecture reporting, prompt formatting, generation, cancellation and unload operations.
- Generation/model work runs away from the render loop; results and status updates are returned through the application action queue.
- The initial release uses one loaded model at a time. The catalog provides Orbis Nano, Orbis Lite and Orbis Plus, and the selected model identity is persisted.
- RuntimeSettingsStore writes ORBSCFG3 settings, including model ID and model-library root. It reads ORBSCFG1 and ORBSCFG2 legacy settings and migrates them to the current defaults.
- Settings validation bounds CPU threads, context length, output tokens, temperature and top-p before native allocation.
- The selected model file is checked against its pinned size and SHA-256 sidecar before it is passed to the native engine.
- Cancellation/reset and real-model host smoke paths are exercised in release CI. The native host smoke test loaded, formatted, generated with, cancelled/reset and unloaded all three pinned GGUF files.

## Lifecycle invariants

- Only one model is intended to be resident in the initial release.
- Model switching must stop active generation and release the old model before loading the next one.
- Native calls must not block the OrbisGL render loop.
- Stop/cancel must be safe to request repeatedly.
- A failed validation or model load must produce a recoverable error, not a false Ready state.
- Local inference must never silently fall back to a remote service.
- The UI must not invent progress or claim a model is loaded before the backend confirms it.

## CI evidence

The release validation workflow passed managed runtime/settings regressions and real-model host inference on 2026-11-29. The final package workflow also compiled the managed application and native PRX and assembled the unsigned PS4 package.

## Remaining target-console checks

- Verify PRX loading and every managed P/Invoke call on a physical PS4 and the declared firmware.
- Verify all three model load/switch/cancel/unload paths on the console.
- Exercise stop, app exit and repeated lifecycle transitions under real device memory pressure.
- Capture actual load time, peak memory, tokens per second, thermals and stability.

A green host workflow and a successfully cross-compiled PRX are not a physical-console runtime pass.
