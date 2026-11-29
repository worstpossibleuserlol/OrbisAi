# Model catalog metadata

This directory is the logical catalog layer for Orbis Nano, Orbis Lite and Orbis Plus. The canonical catalog is currently `../manifest.json`.

The catalog owns stable OrbisAI IDs, display names, base-model attribution, GGUF source repository, file name, quantization, approximate size, license reference, integrity values and verification status.

Do not store native runtime pointers, temporary download state or conversation content in the catalog. A model is selectable only after its installed file passes integrity and engine compatibility checks.
