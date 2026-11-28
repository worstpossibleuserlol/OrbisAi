# PS4 package assets

The supplied OrbisAI logo is embedded in the managed UI from assets/orbisai-logo.jpg.base64.

The package launcher icon is generated from that exact supplied logo by running:

    python -m pip install Pillow
    python scripts/generate-icon0.py

The script decodes the base64 JPEG source, fits the image into a 512×512 dark navy canvas without stretching, writes package/sce_sys/icon0.png, and verifies the PNG dimensions. The generated icon is checked into the active OrbisGL UI branch.

This folder is not yet a complete PS4 package. Application metadata, param.sfo, GP4, the EBOOT/Mono bootstrap, the native inference PRX, runtime dependencies, model weights, and final PKG still need to be produced and validated. Do not treat this folder as an installable build.
