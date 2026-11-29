# Bundled models and first launch

OrbisAI 2.0.0 is one PS4 application package containing the OrbisGL app, native llama.cpp PRX, runtime assets and all three GGUF model files. The weights are installed with the app under /app0/models.

**No model import is required.** There is no GGUF file picker, model-copy step, separate model installer, or on-console model download.

## Included models

| Model | Base model | Quantization | Exact file size |
|---|---|---|---:|
| Orbis Nano | SmolLM2 360M Instruct | Q4_K_M | 270,590,560 bytes |
| Orbis Lite | Qwen3 0.6B | Q4_K_M | 484,220,320 bytes |
| Orbis Plus | Qwen2.5 1.5B Instruct | Q4_K_M | 986,048,512 bytes |

All files are pinned by immutable source revisions and SHA-256 values in models/manifest.json. The combined weights are 1,740,859,392 bytes before app/runtime overhead.

## First launch

1. Launch OrbisAI from the PS4 home screen.
2. OrbisAI initializes its local engine and automatically starts loading the saved assistant (Orbis Nano on a fresh settings profile).
3. When the status reads **READY**, enter a prompt in Chat and press Send.
4. Open Model Center to select Lite or Plus and choose **Load Selected Model** to switch.

Only one model is kept loaded at a time. Switching models waits for the current operation, unloads the previous model, verifies the next bundled file and then loads it. The app does not use a cloud fallback.

## Settings and performance

The settings screen controls CPU threads, context length, output-token limit, temperature and top-p. Changes apply on the next model load. All three model files occupy package/install storage, but only one is resident in inference memory at a time.

The model files have passed real host-side llama.cpp smoke tests. Their fit, speed, memory usage, temperature and stability on a physical PS4 are not yet established. Treat any model that fails on a target console as unavailable rather than assuming its host result guarantees device compatibility.

## Offline and privacy behavior

After the PKG is installed, normal inference uses the bundled local model and native engine. Model loading and prompt generation do not need a provider API key, account login, network service or separate model download. Conversation and settings data are stored locally through the app's PS4 Savedata adapter.
