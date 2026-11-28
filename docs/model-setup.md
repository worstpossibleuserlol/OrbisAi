# Model setup and first-run behavior

## Current local model candidate

OrbisAI's initial model candidate is SmolLM2 135M Instruct in GGUF Q4_K_M format. The repository includes model metadata only; it does not include the model weights.

- Candidate file: SmolLM2-135M-Instruct-Q4_K_M.gguf
- Manifest path: data/models/SmolLM2-135M-Instruct-Q4_K_M.gguf, relative to the OrbisAI data root.
- Model Center default absolute path: /data/OrbisAI/models/SmolLM2-135M-Instruct-Q4_K_M.gguf.
- Format: GGUF
- Prompt template: ChatML
- Reported license: Apache-2.0; verify the exact artifact and model card before redistribution.
- Estimated size: approximately 105 MB; check the downloaded file's actual size and checksum.

The application does not download the file. Copy a valid GGUF to the PS4 through a trusted local transfer method before using Model Center.

## Loading a model

1. Open Model Center from the OrbisAI sidebar.
2. Select the model path field and use the PS4 on-screen keyboard to enter the full path to the local GGUF file.
3. Select Load Model.
4. Wait for the local loader to report success or a specific error.
5. Return to Chat and send a message.

The model loader checks that the path is rooted and the file exists before calling the native engine. llama.cpp then validates and loads the GGUF. If loading fails, the application shows the returned error and does not fall back to a cloud service.

## Runtime settings

The Settings page exposes these saved local values:

- CPU threads: 1–16; default 4.
- Context length: 128–4096 tokens; default 512.
- Maximum generated tokens: 1–1024, and less than the context length; default 192.
- Temperature: 0–2; default 0.7.
- Top-p: greater than 0 and up to 1; default 0.9.

Settings are stored in the OrbisAI PS4 Savedata slot when that mount is available. Save Settings validates the values. The native engine receives them on the next model load; changing them does not silently restart a loaded model.

These are configuration bounds, not guaranteed performance recommendations. A higher context, thread count, or output limit can increase memory use and CPU load. Measure actual peak memory, load time, temperature, and generation speed on the target hardware before choosing final defaults.

## Context and conversation history

The UI formats recent saved user/assistant turns as ChatML before generation. Older history is trimmed first to keep the context within an approximate character budget. The current user prompt is never silently truncated. The native tokenizer performs the final token-count check; if the actual token count exceeds the configured context, it returns a local error.

The character budget is an estimate only. Multilingual text and unusual tokenization can use more tokens than expected.

## Offline guarantees and release state

The runtime does not require sign-in, an API key, model download, or remote inference. The model must be present locally. The native inference PRX has been cross-compiled with the pinned OpenOrbis SDK and committed to the branch. The managed OrbisGL application and its conversation/settings tests pass Windows CI. The model candidate has not yet been loaded or benchmarked on a PS4, and PRX loading/PInvoke/runtime behavior remain unverified on the intended firmware.
