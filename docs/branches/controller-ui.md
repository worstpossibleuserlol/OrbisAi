# Controller UI branch — OrbisAI 2.0.0

## Ownership

This branch owns the OrbisGL television interface, DualShock 4 navigation/focus, PS4 text-entry path, profile presentation and user-facing runtime/error states.

It consumes runtime, storage and built-in-tool contracts. It must not invoke llama.cpp directly or invent backend state.

## Integrated interface

- The design target is a 1920×1080, 16:9 landscape television layout with a 48 px safe margin and readable chat typography.
- The application includes Chat, History, Models, Storage, Tools, Diagnostics, Settings and About surfaces.
- Chat includes the conversation view and composer, with generation/stop states and a model identity selector.
- Model Center selects among three GGUF models already bundled under /app0/models. It has no model-import field, file picker or import/remove buttons; the runtime verifies and loads the selected packaged file.
- History includes search and conversation actions. Storage Center connects to conversation archive import/export and reports measured conversation-file usage.
- Tools exposes a deterministic calculator and local-model-assisted writing, summarization, translation and code explanation.
- Diagnostics reports local engine, selected/loaded model, settings and storage status.
- Controller focus links are wired for the sidebar pages and core actions. The UI includes a PS4 text-entry path and a neutral Local profile fallback where a verified PS4 profile name/avatar is unavailable.
- The supplied OrbisAI logo is embedded in the managed UI and the package workflow generates the PS4 launcher icon from it. The default bundled model loads automatically after startup.

## Controller and TV requirements

- DualShock 4 is the primary input; no required action depends on touch.
- D-pad navigation must always expose a visible focus target.
- Cross confirms, Circle backs/closes, Square stops generation, Triangle starts a new chat from chat context, and Options opens settings.
- Keep the complete interaction inside the 16:9 TV safe area. Preserve readable text, focus contrast and clear Loading, Ready, Generating, Stopping, Unavailable and Error states.
- Keep the active PS4 user label neutral unless the platform provides verified profile information.

## CI evidence

The PS4-configured managed application compiles in the Windows CI workflow. Managed storage/tool tests pass, and the final release validation passed on 2026-11-29. CI validates the code and build output, not physical display geometry or real controller behavior.

## Remaining target-console checks

1. Verify actual 16:9 output, overscan and safe-area placement on a physical PS4/TV.
2. Exercise every page's initial focus, return focus, back and confirm behavior using only DualShock 4.
3. Verify PS4 keyboard text entry, stop/cancel, exit confirmation and focus recovery.
4. Confirm long responses, dialogs, code blocks and error messages do not clip at real output resolutions.

Do not mark television ergonomics or full controller behavior hardware-verified without console screenshots and input-test evidence.
