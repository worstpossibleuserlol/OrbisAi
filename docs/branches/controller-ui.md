# Controller UI branch — OrbisAI 2.0.0

## Ownership

This branch owns the 16:9 OrbisGL presentation layer, DualShock 4 focus/navigation, PS4 keyboard text entry, profile presentation and all user-facing state/error screens.

It consumes stable contracts from runtime, storage and tools. It must not invoke llama.cpp directly or invent state that the backend has not confirmed.

## Existing baseline

- The OrbisGL application uses a 1920×1080 target canvas with a 48 px safe margin.
- The app includes Chat, History, Models, Settings and About pages plus exit confirmation.
- The sidebar profile control uses a local fallback; the current pinned API does not expose a verified display name/avatar flow in this implementation.
- Controller focus and model switching are partially connected.
- Touch controls are disabled in the chat interaction layout.

## 2.0.0 work

1. Preserve a clean, polished 16:9 landscape television layout.
2. Keep text readable from a typical TV viewing distance and all critical controls inside the safe area.
3. Complete deterministic focus order, visible focus indication and predictable Circle/back behavior for every page and modal.
4. Make the composer and PS4 on-screen keyboard usable with DualShock 4 only.
5. Add Orbis Nano/Lite/Plus selector and truthful loading/ready/error states.
6. Add storage center, built-in tools and diagnostics pages using the backend contracts.
7. Show the active PS4 user only when a supported API returns verified information; otherwise show a neutral local profile.
8. Preserve unsent prompts and clear conversation context only after an explicit action.
9. Ensure long responses, code blocks, errors and settings fit the 16:9 layout without clipping.
10. Test display safe areas and every focus transition on a physical console.

## Acceptance criteria

- No required action needs touch input.
- Focus cannot become trapped in hidden controls.
- Back/confirm/stop behavior is consistent.
- 1920×1080 screenshots show no clipped controls inside the safe margin.
- Runtime status and model labels are backend-derived.
- PS4 keyboard input, exit and profile fallback are validated on target hardware.
