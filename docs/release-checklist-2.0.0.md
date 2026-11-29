# OrbisAI 2.0.0 release checklist

This checklist distinguishes source implementation, CI validation and physical-console acceptance. A source feature is not considered hardware-verified merely because it compiles.

## Branch integration

- [x] Core engine ABI v2, llama.cpp integration, cancellation, streaming and native model lifecycle are merged into `release/2.0.0`.
- [x] Three model catalog entries and GGUF importer metadata/quantization validation are merged.
- [x] 16:9 OrbisGL application screens are present: Chat, Conversations, Models, Storage, Tools, Diagnostics, Settings and About.
- [x] Local conversation archive import/export and storage usage reporting are implemented.
- [x] Offline calculator and model-assisted prompt tools are implemented.
- [x] Release branch integration completed by PR #1; follow-up UI/storage/tool work is being integrated directly.
- [ ] Release-branch CI must pass on the final commit after every source change.
- [x] No real GGUF weight files are committed; the PRX is a required native runtime binary packaged separately.

## Model catalog and files

- [x] Orbis Nano, Orbis Lite and Orbis Plus catalog entries exist.
- [x] GGUF architecture, chat-template metadata, and Q4_K_M `general.file_type=15` are validated by the importer.
- [x] Import tests cover supported model identities, architecture/quantization mismatch, metadata and corrupt-file rejection.
- [ ] Pin immutable source revisions for each exact quantized GGUF artifact.
- [ ] Obtain each exact GGUF and record its independently verified SHA-256.
- [ ] Review base-model and quantized-artifact licensing/attribution before redistributing weights.
- [ ] Run the native model smoke test with all three real GGUF files.
- [ ] Measure the installed-size budget including app, runtime, models, caches and temporary import space.

## Engine and managed runtime

- [x] llama.cpp revision is pinned as a submodule.
- [x] Native ABI v2 exports model load/unload, GGUF chat formatting, bounded generation, streaming, cancellation and capability reporting.
- [x] Managed interop checks ABI version and required capability flags.
- [x] Native RAII cleanup is applied to batch and sampler resources.
- [x] One model is intended to be loaded at a time; selected model identity is persisted in versioned runtime settings.
- [x] Streaming and cancellation code paths are integrated.
- [ ] Add and pass native/managed cancellation-reset-unload-destroy race tests on the actual target runtime.
- [ ] Prove selected GGUF template and tokenizer behavior for every exact model binary.
- [ ] Capture target-console peak memory, model load time, tokens/second and repeated-run stability.

## Storage and privacy

- [x] ORBA v1 conversation format remains readable.
- [x] Managed conversation create/list/load/save/rename/delete and startup backup recovery exist.
- [x] Conversation search is available in the History UI.
- [x] ORBA archive import validates the source and assigns a new conversation ID.
- [x] ORBA archive export validates the source and refuses overwrite.
- [x] Runtime settings are versioned; legacy ORBSCFG1 settings migrate to ORBSCFG2 defaults.
- [x] Conversation storage size can be reported from actual file lengths.
- [ ] Build a rebuildable conversation index and test index corruption/reconstruction.
- [ ] Test low-space/full-storage and power-loss behavior against real PS4 Savedata.
- [ ] Validate a user-selected external model-library path through supported PS4 filesystem APIs; the current path entry requires an already-mounted accessible location.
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

- [x] Model manifest validation and model import regression tests passed on the prior integrated feature commit.
- [x] Portable conversation/storage and controller tests passed on the prior integrated feature commit.
- [x] Native llama.cpp host bridge and cancellation regression tests passed on the prior integrated feature commit.
- [x] Managed OrbisGL build and managed storage tests passed on the prior integrated feature commit.
- [x] OpenOrbis native PRX cross-build passed on the prior integrated feature commit.
- [x] Unsigned `OrbisAI_2.0.0.pkg` assembled and its PKG header/size validated on the prior integrated feature commit.
- [ ] Re-run all of the above against the current final release commit after the latest tools/storage/UI changes.
- [ ] Record final PKG SHA-256 and required package metadata for the final commit.
- [ ] Install and launch the PKG on a physical PS4.
- [ ] Verify Mono bootstrap and native PRX loading on the declared firmware.
- [ ] Complete local inference with all three exact models on hardware.
- [ ] Test offline generation, stop/cancel, model switching, save/reopen, archive export/import and clean exit on hardware.
- [ ] Record firmware, build SHA, model hashes, settings and measured resource results.

## Release decision

The implementation and CI package pipeline are not the same as a fully device-verified release. Do not mark 2.0.0 fully complete until every required model and physical-console gate above has passing evidence.
