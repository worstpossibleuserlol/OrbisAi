## What this change does

Describe the user-visible or engineering change and the problem it solves.

## Branch ownership

- [ ] This PR targets `release/2.0.0`.
- [ ] The changes belong to the branch's documented responsibility.
- [ ] No generated build outputs, model weights or local secrets are committed.
- [ ] Cross-branch interface changes update the relevant contract documentation.

## Validation

List exact commands and results. Mark host/CI checks separately from physical-console checks.

- [ ] Model catalog validation (when model files/configuration change).
- [ ] Portable C++ storage/controller tests (when affected).
- [ ] Native host build and cancellation/lifecycle tests (when affected).
- [ ] Managed OrbisGL build and managed tests (when affected).
- [ ] OpenOrbis PRX cross-build (when native or toolchain code changes).
- [ ] PS4 hardware validation (only check when actually performed).

**Host/CI evidence:**

**Physical PS4 evidence, if any:**

## Offline and privacy review

- [ ] No cloud inference, telemetry, API-key requirement or mandatory OrbisAI login introduced.
- [ ] No hidden network requests introduced into normal app usage.
- [ ] User data and model files remain in documented, supported local storage locations.
- [ ] Any model source, quantized artifact license, attribution and checksum are documented.

## TV/controller review

- [ ] 16:9 landscape 1920×1080 target is preserved.
- [ ] DualShock 4 navigation remains usable.
- [ ] No touch-only action is required.
- [ ] Loading, unavailable and error states reflect real backend state.

## Known limitations

List anything not implemented, not tested, firmware-dependent or still requiring a physical PS4.
