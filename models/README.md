# OrbisAI 2.0.0 bundled model catalog

OrbisAI ships as **one PS4 application PKG** with all three GGUF model files inside the same package. The app reads the files directly from the package's read-only /app0/models directory. There is no model import screen, file picker, separate model installer, or model download on the console.

## Included model files

| Assistant | Base model | Architecture | Quantization | Exact file size |
|---|---|---|---|---:|
| Orbis Nano | HuggingFaceTB/SmolLM2-360M-Instruct | llama | Q4_K_M | 270,590,560 bytes |
| Orbis Lite | Qwen/Qwen3-0.6B | qwen3 | Q4_K_M | 484,220,320 bytes |
| Orbis Plus | Qwen/Qwen2.5-1.5B-Instruct | qwen2 | Q4_K_M | 986,048,512 bytes |

The exact immutable revisions, filenames, hashes, licenses and install paths are pinned in models/manifest.json and mirrored by the managed catalog. All three total **1,740,859,392 bytes** (about 1.62 GiB) before the application/runtime overhead.

## Build-time download and validation

The model downloader is a build/CI tool, not an end-user setup step. It obtains files from immutable Hugging Face revisions and verifies exact byte size and SHA-256 before the package builder stages them.

Run it on a connected development computer:
- python3 tools/download-models.py --output-dir /tmp/orbisai-models --timeout 300
- python3 tools/download-models.py --output-dir /tmp/orbisai-models --verify-only

The final package script independently re-checks each file's size, GGUF magic and SHA-256, then places it at the exact catalog path inside the staged PS4 app:

- /app0/models/nano/SmolLM2-360M-Instruct-Q4_K_M.gguf
- /app0/models/lite/Qwen_Qwen3-0.6B-Q4_K_M.gguf
- /app0/models/plus/Qwen2.5-1.5B-Instruct-Q4_K_M.gguf

The weights are excluded from Git history. The output PKG contains the application, native PRX, runtime assets and all three models together. The release workflow must keep the resulting PKG below GitHub's 2 GiB per-release-asset limit.

## Runtime behavior

On first launch, OrbisAI starts loading the selected bundled model (Orbis Nano by default). Users can select Orbis Lite or Orbis Plus from Model Center and choose **Load Selected Model**. Only one model is resident in inference memory at a time; switching unloads the old model before loading the next one.

At load time, the application re-checks the bundled file's pinned byte size and SHA-256. The native engine then validates the actual GGUF/model architecture. The GGUF's embedded chat template is used for formatting, rather than applying one hard-coded template to every model.

## Verification boundaries

The three exact model files previously passed real host-side llama.cpp tests for load, embedded-template formatting, generation, cancellation/reset and unload. This verifies the model artifacts on a host, not the PS4's memory envelope, performance, temperature, stability, firmware compatibility or native PRX loading. Those require a physical-console test.
