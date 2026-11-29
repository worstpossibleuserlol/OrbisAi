# OrbisAI 2.0.0 model catalog

The three OrbisAI model identities use externally hosted GGUF Q4_K_M files. Their exact repository revisions, byte sizes and file SHA-256 values are pinned in `manifest.json` and mirrored in the managed catalog. The model files are not committed to Git or embedded in the PS4 PKG.

| Assistant | Base model | GGUF source repository | Exact file size |
|---|---|---|---:|
| Orbis Nano | HuggingFaceTB/SmolLM2-360M-Instruct | [unsloth/SmolLM2-360M-Instruct-GGUF](https://huggingface.co/unsloth/SmolLM2-360M-Instruct-GGUF) | 270,590,560 bytes |
| Orbis Lite | Qwen/Qwen3-0.6B | [SandLogicTechnologies/Qwen3-GGUF](https://huggingface.co/SandLogicTechnologies/Qwen3-GGUF) | 484,220,320 bytes |
| Orbis Plus | Qwen/Qwen2.5-1.5B-Instruct | [second-state/Qwen2.5-1.5B-Instruct-GGUF](https://huggingface.co/second-state/Qwen2.5-1.5B-Instruct-GGUF) | 986,048,512 bytes |

The exact filenames are in the manifest. Orbis Lite's source file is named `Qwen_Qwen3-0.6B-Q4_K_M.gguf`; it is not the older `Qwen3-0.6B-Q4_K_M.gguf` spelling.

## Immutable artifact pins

The manifest records the full Hugging Face repository commit SHA and the GGUF file's LFS SHA-256 digest, not a moving `main` URL. The pinned revision is used by the downloader URL; the expected size and digest are checked again before a file is accepted.

| Assistant | Repository revision | GGUF SHA-256 |
|---|---|---|
| Orbis Nano | `391ed11137586e383b1be0fab9acf01d282c2e11` | `16c7f1667fea34bacad196a57b548effcb37614db4ab5677a20c8c7b823b9e63` |
| Orbis Lite | `0ff80557816c928e1150755a76ca4f8a7c389311` | `9acfc1e001311f34b4252001b626f2e466d592a42065f66571bff3790d4e1b14` |
| Orbis Plus | `8627dadc44ba2398576a98a26de73802f92ba77a` | `8ffcf166d3467df1c38991fa6196c8798b7e2bb9101d8fa34f6cd3c186913f14` |

These file hashes are the LFS SHA-256 OIDs reported in the immutable Hugging Face file-tree metadata for those revisions. The quantized model repository cards and base-model cards report Apache-2.0; retain the linked source cards and notices with any redistributed files.

## Download on a connected computer

From the repository root, run:

```sh
python3 tools/download-models.py
```

The script downloads all three exact files into `models/downloads/<model-id>/`. It streams each file, checks the expected byte count, calculates SHA-256, and only moves the temporary download into place after both checks pass. Existing valid files are reused; an existing invalid file is not silently overwritten.

To download one model:

```sh
python3 tools/download-models.py --model orbis-lite
```

To re-check all downloaded files without using the network:

```sh
python3 tools/download-models.py --verify-only
```

To replace an invalid local file deliberately:

```sh
python3 tools/download-models.py --model orbis-lite --overwrite
```

Interrupted downloads leave no final file. A retry restarts the incomplete transfer; the script does not resume partial downloads. Keep downloaded GGUF files out of Git. Copy each model into the matching catalog folder under a PS4-visible writable location, then set Model Center's full installed-model path to that model's catalog destination (for example, `<library-root>/models/nano/SmolLM2-360M-Instruct-Q4_K_M.gguf`). Model Center derives and persists the library root. The folder must already be mounted; OrbisAI does not mount USB devices. The app itself never downloads models and inference does not require network access.

## Quantization and importer checks

All three entries use Q4_K_M. The importer checks GGUF architecture, embedded `tokenizer.chat_template`, and `general.file_type=15` before import. The production import path also checks the catalog-pinned exact file size and SHA-256 before promotion. It records the repository and revision in the model sidecar; installed model checks re-hash the file against the pinned catalog digest.

The native llama.cpp loader remains the final authority for tensor compatibility. Passing the metadata and checksum checks does not guarantee that the full model loads within PS4 memory limits or generates a response at an acceptable speed.

## Storage budget

The three pinned files total 1,740,859,392 bytes (about 1,741 MB decimal) before the application, runtime, temporary import space, caches and backups. The planned 2,000 MB total-install ceiling is provisional and must be measured on the target console.

## Prompt templates and runtime acceptance

The runtime uses the chat template embedded in each GGUF, rather than applying one hard-coded ChatML prompt to every model. The native model-smoke test passed with each exact pinned file on an Ubuntu host: architecture query, embedded-template formatting, tokenization/generation, cancellation/reset and unload all completed. Physical PS4 loading, performance, memory and stability remain release gates; host success does not prove target-device compatibility.

## Useful commands

```sh
python3 tools/validate-model-manifest.py
python3 -m unittest discover -s tests -p 'test_model_*.py' -v
python3 tools/download-models.py --verify-only
```
