# PS4 package assets

The supplied OrbisAI logo is embedded in the managed UI from `assets/orbisai-logo.jpg.base64`.

The package launcher icon is generated from that exact supplied logo by running:

    python -m pip install Pillow
    python scripts/generate-icon0.py

The script writes and verifies the 512×512 `package/sce_sys/icon0.png` asset. CI has successfully generated it.

## Current package inputs

- OrbisGL managed application source: present; Windows CI compiles the `ORBIS` configuration.
- Native inference module: `package/sce_module/liborbisai_native.prx`, generated using the pinned OpenOrbis toolchain.
- Launcher icon: `package/sce_sys/icon0.png`, generated and validated by CI.
- Local model weights: not bundled.
- Mono bootstrap/runtime template: must be supplied locally to the packaging script.
- Final `param.sfo`, GP4 and PKG: not yet generated or validated.

The repository does not bundle the Mono template/runtime. To stage a package, obtain a compatible local PS4-OpenOrbis-Mono template, set `MONO_TEMPLATE_DIR` and `OO_PS4_TOOLCHAIN`, then run `scripts/package-orbisai.sh`. The template's firmware compatibility must be checked separately; its upstream README only documents tests on firmware 6.72 and 9.00.

This directory is therefore not yet an installable PKG. A successful native PRX build and managed host build do not substitute for the final package or a real-console launch test.
