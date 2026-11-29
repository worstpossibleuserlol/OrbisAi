# OrbisAI 2.0.0 release checklist

This checklist distinguishes source implementation, CI validation and physical-console acceptance. A source feature is not considered hardware-verified merely because it compiles.

## Branch integration

- [x] Core engine ABI v2, llama.cpp integration, cancellation, streaming and native model lifecycle are merged into `release/2.0.0`.
- [x] Three model catalog entries and GGUF metadata/quantization checks are merged; the shipped app uses a bundled-file verifier, not a model importer.
- [x] 16:9 OrbisGL application screens are present: Chat, Conversations, Models, Storage, Tools, Diagnostics, Settings and About.
- [x] Local conversation archive import/export and storage usage reporting are implemented.
- [x] Offline calculator and model-assisted prompt tools are implemented.
- [x] Release branch integration completed by PR #1; follow-up UI/storage/tool work is being integrated directly.
- [x] Release-branch CI passed on source commit `f08143c5204029c401c1dda4a047bf5ec5e7564f` ([validation](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46233525335), [final package](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46233525375)).
- [x] No real GGUF weight files are committed to Git history; the release PKG contains the PRX and all three pinned GGUF files.

## Model catalog and bundled files

- [x] Orbis Nano, Orbis Lite and Orbis Plus catalog entries exist.
- [x] GGUF architecture, chat-template metadata, and Q4_K_M `general.file_type=15` are validated by the importer.
- [x] Model metadata tests cover supported model identities, architecture/quantization mismatch, metadata and corrupt-file rejection. The importer is not compiled into the shipped UI app.
- [x] Pin a full immutable source revision for each exact quantized GGUF artifact.
- [x] Record each exact GGUF LFS SHA-256 and byte size in the manifest and managed catalog.
- [x] Verify the upstream quantized repository metadata and base-model cards report Apache-2.0; retain notices before any redistribution.
- [x] Add a connected-computer downloader that fetches immutable revisions and verifies exact size and SHA-256 before promoting files.
- [x] Download all three pinned model files in release CI and verify their exact size and SHA-256 before the native smoke test.
- [x] Run the native model smoke test with all three real GGUF files on the Ubuntu host; llama, qwen3 and qwen2 all passed load, chat formatting, generation, cancellation/reset and unload ([run #46233525335](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46233525335)).
- [x] Implement build-time acquisition and SHA-256 validation of all three weights, staging under /app0/models in the single PKG.
- [x] Remove model-import controls and compile the standalone bundled-model verifier instead of the importer into the shipped app.
- [ ] Verify the new bundled-model package workflow, final PKG size and release-asset upload in GitHub Actions.
- [ ] Measure the installed-size budget including app, runtime, models, caches and temporary import space.

## Engine and managed runtime

- [x] llama.cpp revision is pinned as a submodule.
- [x] Native ABI v2 exports model load/unload, GGUF chat formatting, bounded generation, streaming, cancellation and capability reporting.
- [x] Managed interop checks ABI version and required capability flags.
- [x] Native RAII cleanup is applied to batch and sampler resources.
- [x] One model is intended to be loaded at a time; selected model identity is persisted in versioned runtime settings.
- [x] Streaming and cancellation code paths are integrated; release smoke tests exercise cancellation/reset with each real GGUF model on a host.
- [ ] Add and pass native/managed cancellation-reset-unload-destroy race tests on the actual target runtime.
- [x] Exercise embedded chat-template formatting and tokenization/generation for all three exact GGUF binaries in the host smoke test; PS4-specific behavior remains open.
- [ ] Capture target-console peak memory, model load time, tokens/second and repeated-run stability.

## Storage and privacy

- [x] ORBA v1 conversation format remains readable.
- [x] Managed conversation create/list/load/save/rename/delete and startup backup recovery exist.
- [x] Conversation search is available in the History UI.
- [x] ORBA archive import validates the source and assigns a new conversation ID.
- [x] ORBA archive export validates the source and refuses overwrite.
- [x] Runtime settings use ORBSCFG3 with a persisted model-library root; ORBSCFG1/2 settings remain readable and migrate to the default root.
- [x] Conversation storage size can be reported from actual file lengths.
- [x] Build a checksummed rebuildable conversation index; host tests verify missing/corrupt index reconstruction and lazy history summaries.
- [ ] Test low-space/full-storage and power-loss behavior against real PS4 Savedata.
- [x] Add a configurable model-library root, persist it, route model import/remove/load through it, and reject paths that do not match the selected model's catalog slot.
- [x] Verify the selected installed model against its catalog-pinned size/SHA-256 sidecar before passing it to llama.cpp.
- [x] Model weights are read directly from the installed app package; no external model-library mount is needed.
- [ ] Verify that /app0/models is readable on the declared physical PS4 firmware.
- [x] No cloud inference endpoint or provider API key is used by the local generation path.

## Television UI and tools

- [x] 1920×1080 16:9 landscape design target.
- [x] DualShock focus links are present for the new sidebar pages and core actions.
- [x] Model selector reflects selected identity; selection is saved locally when settings storage is available.
- [x] Storage Center supports archive import/export and reports conversation file usage.
- [x] Tools page has deterministic calculator plus summarize, translate, writing and code explanation prompts.
- [x] Code explanation tool explicitly never executes supplied code.
- [x] Diagnostics screen reports local engine, selected/loaded model, settings and storage status.
- [ ] Verify all page transitions, focus return, PS4 keyboard entry, stop, exit and TV safe area on physical hardware.
- [ ] Verify model-assisted tool outputs with real local model files and cancellation.

## Build and device release gate

- [x] Model manifest validation and managed model-import regression tests passed on final release validation.
- [x] Portable conversation/storage and controller tests passed on final release validation; managed archive import/export and runtime settings tests also passed.
- [x] Native llama.cpp host bridge and cancellation regression tests passed on final release validation.
- [x] Managed OrbisGL build and managed storage/tool regression tests passed on final release validation.
- [x] OpenOrbis native PRX cross-build passed on final package workflow.
- [ ] New single-package build containing all three GGUFs is assembled, verified below 2 GiB and published as a GitHub Release asset.
- [x] Re-ran the complete CI validation and package workflows against source commit `f08143c5204029c401c1dda4a047bf5ec5e7564f`.
- [x] Record final PKG SHA-256, size, Title ID and Content ID in `package/README.md`.
- [ ] Install and launch the new bundled-model PKG on a physical PS4.
- [ ] Verify Mono bootstrap and native PRX loading on the declared firmware.
- [ ] Complete local inference with all three exact models on hardware.
- [ ] Test offline generation, stop/cancel, model switching, save/reopen, archive export/import and clean exit on hardware.
- [ ] Record firmware, build SHA, model hashes, settings and measured resource results.

## Release decision

The implementation and CI package pipeline are not the same as a fully device-verified release. Do not mark 2.0.0 fully complete until every required model and physical-console gate above has passing evidence.
