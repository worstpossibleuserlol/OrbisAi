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

No physical PS4 launch, Mono/PRX runtime load, GGUF model load, offline inference, controller session or storage recovery test is proven by this GitHub Actions run. Those are still manual console gates.

## Next validation gates

1. Run the 2.0.0 host and managed validation workflows after each feature branch changes code.
2. Test the v2 model manifest and its validator/unit tests.
3. Rebuild the engine and compare the native exports with managed declarations.
4. Build a v2 package from one release commit, then record package size and SHA-256.
5. Install and validate on physical PS4 hardware before marking 2.0.0 complete.
