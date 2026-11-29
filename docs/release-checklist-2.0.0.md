# OrbisAI 2.0.0 release checklist

This checklist is the release gate for the 2.0.0 integrated branch. A checkbox is marked complete only when the corresponding source change or test evidence exists. Host CI and physical-console validation remain separate.

## Branch integration

- [ ] Engine contract reviewed and merged.
- [ ] Models catalog/import implementation reviewed and merged.
- [ ] Runtime lifecycle and safe switching reviewed and merged.
- [ ] Storage implementation reviewed and merged.
- [ ] TV/controller UI work reviewed and merged.
- [ ] Built-in offline tools reviewed and merged.
- [ ] Validation workflow passes against the final release commit.
- [ ] No generated build output or model weight binaries are committed to source branches.

## Model catalog and files

- [ ] Orbis Nano GGUF source revision pinned.
- [ ] Orbis Nano GGUF file obtained and SHA-256 recorded.
- [ ] Orbis Lite GGUF source revision pinned.
- [ ] Orbis Lite GGUF file obtained and SHA-256 recorded.
- [ ] Orbis Plus GGUF source revision pinned.
- [ ] Orbis Plus GGUF file obtained and SHA-256 recorded.
- [ ] Base-model and quantized-artifact licensing/attribution reviewed independently.
- [ ] All three files pass GGUF metadata and engine compatibility checks.
- [ ] Model import detects truncated/corrupt files and preserves any previously valid installation.
- [ ] Installed-size budget is measured, including app, runtime, models and required data.

## Engine and runtime

- [ ] llama.cpp commit is pinned and recorded.
- [ ] Native ABI declarations match managed interop declarations.
- [ ] Token streaming or bounded incremental output is implemented and tested.
- [ ] Cancellation/reset/unload/destroy race tests pass.
- [ ] Model-specific GGUF chat-template handling passes for all three models.
- [ ] Only one model/context is resident in the initial PS4 profile.
- [ ] Failed loads and model switches leave the app in a recoverable state.
- [ ] Peak memory and load/generation timing are captured from the target console.

## Storage and privacy

- [ ] Existing ORBA v1 conversations remain readable or have a tested migration path.
- [ ] Conversation index rebuild and corruption recovery pass.
- [ ] Search, rename, delete, export and import pass.
- [ ] Interrupted writes and full-storage failures preserve valid prior data.
- [ ] GGUF files are not placed in the current 16 MiB conversation/settings Savedata area.
- [ ] Runtime operates without network access; no silent cloud fallback exists.
- [ ] No separate OrbisAI account/login or provider API key is required.

## Television UI and tools

- [ ] 16:9 landscape 1920×1080 layout verified on the target display.
- [ ] Safe area, text legibility and overscan checked on hardware.
- [ ] Every screen is fully navigable with DualShock 4.
- [ ] PS4 keyboard, modal focus return, back/confirm and stop behavior pass.
- [ ] Active PS4 user is shown only when platform APIs provide verified details; fallback is neutral.
- [ ] Calculator, writing, summary, translation and code explanation pass their tests.
- [ ] Tool actions are local, bounded and cancellable.

## Build and device release gate

- [ ] Managed app build passes.
- [ ] Model manifest validation and unit tests pass.
- [ ] Portable storage/controller tests pass.
- [ ] Native host regression tests pass.
- [ ] OpenOrbis native PRX cross-build passes.
- [ ] 2.0.0 unsigned PKG assembles from the same release commit.
- [ ] PKG structure, title ID, required files, size and SHA-256 are recorded.
- [ ] PKG installs and launches on a physical PS4.
- [ ] Mono and native PRX load successfully on the declared firmware.
- [ ] All three exact GGUF models complete local inference on hardware.
- [ ] Cancel, switch, save/reopen, exit and offline scenarios pass on hardware.
- [ ] Final test report includes firmware, build SHA, model hashes, settings and measured resource results.

## Release decision

Do not call OrbisAI 2.0.0 complete while any required physical-console gate is unchecked. A passing GitHub Actions run proves only the checks executed by that workflow.
