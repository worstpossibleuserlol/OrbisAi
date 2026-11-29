# OrbisAI 3.0.0 release checklist

## Alpha — inference and UI foundations
- [ ] Managed PS4-configured application compiles.
- [ ] Native PRX cross-compiles against the pinned OpenOrbis SDK.
- [x] Existing 16:9 OrbisGL controller UI is retained.
- [x] Clear-transcript flow detaches stale assistant stream controls.
- [ ] Review native cancellation and model-switch paths on a physical console.

## Beta — conversation and AI features
- [ ] Edit Last restores the last prompt and removes that turn from saved context.
- [ ] Regenerate removes the previous turn and runs the same prompt against earlier context.
- [ ] Conversation turn regression tests pass.
- [ ] Existing model choices, streaming, Stop, history search and local built-in tools remain functional.

## Release candidate — performance, stability and tests
- [ ] Managed storage, tool and editor tests pass in Windows CI.
- [ ] Native cancellation regression test passes.
- [ ] All three real GGUF models load, format chat, generate, cancel/reset and unload in host smoke tests.
- [ ] Model manifest and SHA-256 checks pass.
- [ ] PS4 PKG header, size, SFO metadata, directory tree and bundled model layout validate.
- [ ] Generation diagnostics report wall time and response characters without claiming token/s.

## Final — CI-verified artifact
- [ ] Final workflow succeeds on release/3.0.0.
- [ ] OrbisAI_3.0.0.pkg and its SHA-256 file are published.
- [ ] Release notes list exactly which checks passed and which console tests remain.

## Console-only sign-off (not covered by GitHub CI)
- [ ] Install and launch on the target PS4 firmware.
- [ ] Load Nano, Lite and Plus separately on-console.
- [ ] Verify prompt submission, streaming, Stop, Edit Last, Regenerate and controller focus.
- [ ] Verify savedata persistence, history operations and archive import/export on-console.
- [ ] Measure memory use, generation speed, temperature and long-session stability.
