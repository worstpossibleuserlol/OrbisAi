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

- Integrated source commit: `e09bb62c31e97b9efff846ae6a222129da8f5222`.
- Release branch real-model validation commit: `d3a7fd2016e7ceb9fb320efc63c1974d6d4a2a60`.
- [Validation workflow #46231989643](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46231989643): all three jobs passed (managed app/tests, host/catalog/native tests, and real GGUF host inference).
- The job downloaded all three immutable model artifacts and verified each pinned size and SHA-256.
- Native llama.cpp host smoke results: `PASS: llama` (47 response bytes), `PASS: qwen3` (60 response bytes), and `PASS: qwen2` (2 response bytes). Each invocation loaded the real model, formatted a prompt from its embedded chat template, generated non-empty output, and unloaded the model.
- [Unsigned PS4 package workflow #46231851972](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46231851972) passed all three jobs and published `OrbisAI_2.0.0.pkg` (85,131,264 bytes; SHA-256 `5cfdeb71aebdc02c340da82e40e8c01de92737f0b78936e48e82c11293728959`).

These checks validate the exact host-side model artifacts and build pipeline. They do not prove PRX loading, inference speed, memory use, thermals, stability, controller navigation or package installation/launch on any physical PS4.
