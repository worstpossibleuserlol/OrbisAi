# PS4 package assets

The supplied OrbisAI logo is embedded in the managed UI from `assets/orbisai-logo.jpg.base64`.

The launcher icon is generated from that exact logo by running:

    python scripts/generate-icon0.py

The script creates and validates the 512×512 `package/sce_sys/icon0.png` asset.

## Verified v1.0.0 CI package

The integrated OrbisGL branch produced an unsigned PS4 PKG in GitHub Actions:

- Workflow: [OrbisAI final PS4 package, run #46216531700](https://github.com/worstpossibleuserlol/OrbisAi/actions/runs/46216531700).
- Source commit: `d241d428dd7c59228a3bbbbb6437e6b8de8a9063`.
- Result: all three jobs passed — managed application/tests, native PRX cross-build, and PKG assembly/validation.
- Artifact: [OrbisAI_1.0.0.pkg](https://raw.githubusercontent.com/worstpossibleuserlol/OrbisAi/orbisai-pkg-artifacts/.ci-artifacts/package/OrbisAI_1.0.0.pkg).
- Artifact size: 85,131,264 bytes (about 81.2 MiB).
- Title ID: `ORBI26001`.

The package was assembled and its PS4 PKG header/structure validated by CI. It is unsigned and has not been confirmed installed, launched or run on a physical console. The workflow result must not be described as proof of firmware compatibility or working inference.

## OrbisAI 2.0.0 package plan

The current `scripts/package-orbisai.sh` and package workflow still identify the application as v1.0.0. They are a validated baseline, not yet the 2.0.0 release pipeline.

Before producing a 2.0.0 package, the release branch must:
1. Set the version and package metadata from a single 2.0.0 release value.
2. Build the managed app and native PRX from the same release commit.
3. Assemble the Mono template and native module without stale artifact branches.
4. Include the approved model weights only after exact file/license/hash verification, or provide a documented local import path.
5. Check package size and SHA-256 and retain the build manifest.
6. Validate the package with the project validator and then install/launch on physical PS4 hardware.

Model weights are not included in the v1.0.0 package artifact. The 2.0.0 model files remain external candidate assets and are not yet verified for console inference.
