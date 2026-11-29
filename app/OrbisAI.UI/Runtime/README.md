# Managed runtime module

This module will extract inference lifecycle responsibilities from the large UI application class. The UI should call this module through a small managed interface and must never call P/Invoke directly.

Planned source responsibilities:

- `ModelRuntimeCoordinator`: single owner of the native engine handle and serialized lifecycle operations.
- `ModelRuntimeState`: immutable status snapshot for UI rendering.
- `ModelSession`: selected model identity, verified path, model metadata and loaded state.
- `GenerationRequest`: bounded structured conversation input and generation options.
- `GenerationEvent`: status, token chunk, completion, cancellation or error.
- `RuntimeDiagnostics`: bounded local diagnostics without prompt capture by default.

The existing `NativeInferenceBackend.cs` remains the current baseline until this extraction is implemented and tested. Do not add empty class shells or mark the module complete before working tests exist.
