# OrbisAI 2.0.0 baseline validation record

## Baseline source

- Branch: `feature/orbisgl-ui`
- Commit: `d241d428dd7c59228a3bbbbb6437e6b8de8a9063`
- Workflow: [OrbisAI final PS4 package, run #46216531700](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46216531700)
- Result: all three jobs completed successfully.

## Job results

| Job | Result | What it proves |
|---|---|---|
| Build OrbisGL application | Passed | PS4-configured managed app compiled; 35 managed storage/settings assertions passed |
| Cross-compile llama.cpp native PRX | Passed | Pinned engine and native ABI cross-compiled with the selected OpenOrbis toolchain |
| Assemble and validate OrbisAI PKG | Passed | Unsigned v1.0.0 package assembled and package structure/header validation completed |

## Boundaries

This run predates the 2.0.0 branch-specific changes and produces the v1.0.0 package configuration. It does not validate the three 2.0.0 model catalog entries, model import, streaming inference, or the final 2.0.0 release package.

No physical PS4 launch, Mono/PRX runtime load, controller session or Savedata recovery test is proven by this baseline GitHub Actions run. Real GGUF host inference is covered by a later release-branch run (see the current validation section below); target-console behavior remains a manual hardware gate.

## Next validation gates

1. Run the 2.0.0 host and managed validation workflows after each feature branch changes code.
2. Test the v2 model manifest and its validator/unit tests.
3. Rebuild the engine and compare the native exports with managed declarations.
4. Build a v2 package from one release commit, then record package size and SHA-256.
5. Install and validate on physical PS4 hardware before marking 2.0.0 complete.


## Current release-branch validation (2026-11-29)

- Integrated source commit: `f08143c5204029c401c1dda4a047bf5ec5e7564f`.
- [Validation workflow #46233525335](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46233525335): all three jobs passed (managed app/tests, host/catalog/native tests, and real GGUF host inference).
- The job downloaded all three immutable model artifacts and verified each pinned size and SHA-256.
- Native llama.cpp host smoke results: `PASS: llama` (runtime 1.1.0-dev; 47 response bytes; cancel/reset passed), `PASS: qwen3` (runtime 1.1.0-dev; 60 response bytes; cancel/reset passed), and `PASS: qwen2` (runtime 1.1.0-dev; 2 response bytes; cancel/reset passed). Each invocation loaded the real model, formatted its embedded chat template, generated non-empty output, cancelled a streaming generation, reset cancellation, generated again and unloaded the model.
- Managed regression output: built-in tools (14 assertions), model import and catalog/path checks (37 assertions), and conversation store/runtime settings (66 assertions) all passed.
- [Unsigned PS4 package workflow #46233525375](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46233525375) passed all three jobs and published `OrbisAI_2.0.0.pkg` (85,131,264 bytes; SHA-256 `f9cfc46a8561bb5ba190247b213ce0bac732cf988ea3b4e34ec88e08556fb392`).

These checks validate the exact host-side model artifacts, managed path verification and build pipeline. They do not prove PRX loading, inference speed, memory use, thermals, stability, controller navigation or package installation/launch on any physical PS4.
