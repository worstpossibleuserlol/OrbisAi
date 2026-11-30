# OrbisAI 4.0.0 release checklist

Status: 4.0.0 branch validation passed on code commit `ec681737b2e605e57a547e08a301983e1d8b112c`; bundled PKG assembly is still in progress. Physical-console gates remain open.

## Changes in this branch
- [x] Keep UI model-readiness checks independent of the native inference lock.
- [x] Publish readiness only after model load, architecture checks, and unload/disposal transitions.
- [x] Preserve readiness when a model-load cancellation occurs before the native engine replaces the existing model.
- [x] Add an offline AI Self-Test that exercises the active model's chat-template and inference path.
- [x] Require the self-test marker in the returned response.
- [x] Keep self-test output out of the saved conversation history.
- [x] Add a concurrent readiness-state regression test.
- [x] Set the app/package version metadata to 4.0.0.
- [x] Add dedicated 4.0.0 validation and package workflows.

## CI gates
- [x] Managed PS4-configured application builds and managed tests pass.
- [x] Managed storage/workspace tests pass (313 workspace assertions; 358 conversation/runtime assertions).
- [x] Portable codec and controller tests pass.
- [x] Native inference library and cancellation tests pass.
- [x] All pinned GGUF artifacts verify and all three real-model host smoke tests pass.
- [x] OpenOrbis native PRX cross-build passes.
- [ ] Bundled unsigned PKG assembly and header validation pass.

## Physical PS4 gates
- [ ] Install and launch on the intended PS4 firmware.
- [ ] Confirm diagnostics refresh and controller navigation remain responsive during a long generation.
- [ ] Run AI Self-Test with Nano, Lite, and Plus individually.
- [ ] Confirm Stop cancels self-test and normal generation without leaving controls stuck.
- [ ] Check memory, temperatures, model load time, and long-session stability.
- [ ] Confirm the app remains offline during self-test and normal inference.

A successful GitHub Actions run validates its stated host/build steps only. It does not replace the physical-console gates above.
