# OrbisAI 3.1.0 release checklist

Status: implementation and CI validation in progress. Do not describe this branch as a verified final release until all required gates pass.

## Source and behavior
- [ ] Confirm 3.0.0 source remains unchanged.
- [ ] Confirm OrbisGL 16:9 TV UI and DualShock 4 navigation.
- [ ] Confirm the three bundled models remain Nano, Lite and Plus.
- [ ] Confirm only one model can be loaded at a time.
- [ ] Confirm all runtime and workspace features remain offline.

## Tests
- [ ] Managed application builds with the PS4 ORBIS configuration.
- [ ] Managed tests pass, including ORBSCFG1–ORBSCFG4 migration and repeat-penalty validation.
- [ ] Native ABI v3 layout/capability and repeat sampler behavior are validated.
- [ ] Workspace context, Markdown, prompt library, metadata, draft and benchmark tests pass.
- [ ] Native host build and cancellation/ABI tests pass.
- [ ] Real Nano, Lite and Plus GGUF host inference smoke tests pass.

## Package
- [ ] OpenOrbis native PRX cross-build succeeds.
- [ ] Managed build and native PRX are assembled into one PKG.
- [ ] Nano, Lite and Plus are present under /app0/models and SHA-256 verified.
- [ ] PKG header and size validation pass.
- [ ] Publish OrbisAI_3.1.0.pkg and its SHA-256 file only after all CI jobs pass.

## Physical console testing (separate from CI)
- [ ] Install and launch on a physical PS4 with the intended firmware.
- [ ] Validate OrbisGL display, TV safe area and controller focus.
- [ ] Load and chat with each bundled model, sequentially.
- [ ] Measure peak RAM, model-load time, prompt processing, generated tokens/s and thermals.
- [ ] Test cancellation, repeated model switching, draft recovery, savedata behavior and long sessions.
