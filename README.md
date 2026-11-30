<p align="center">
  <strong>offline AI assistant for PlayStation 4</strong><br />
  <a href="assets/orbisai-logo.jpg.base64">official OrbisAI logo source</a>
</p>

<h1 align="center">OrbisAI</h1>

<p align="center">
  An offline-first AI assistant project for PlayStation 4.
  <br />
  Local inference • Controller-focused interface • No account required
</p>

---

## Overview

**OrbisAI** is an experimental AI assistant project intended to run directly on a PlayStation 4 console. Its central goal is simple: provide a small, local language model that can answer prompts without depending on a hosted AI service.

The project is designed around local execution. The intended runtime does not require an API key, account login, cloud inference endpoint, or internet connection to generate a response. All three GGUF model files are packaged inside the same OrbisAI PKG under /app0/models; the app verifies the selected model and loads it directly without an import step or separate model installer. Conversations and settings remain local.

OrbisAI is being developed with the constraints of console hardware in mind. The initial direction favors a compact model, conservative CPU settings, bounded memory use, and a controller-friendly interface rather than assuming that desktop-class resources are available.

> **Bundled-build status:** the release branch now contains a single-PKG packaging path that downloads the three pinned GGUF files, verifies their exact sizes and SHA-256 values, stages them under /app0/models, and publishes the resulting unsigned PKG as a GitHub Release asset. The previous 85 MiB package did not include model weights and is superseded by this bundled build target. The new package must pass its updated CI run before it is considered built. A green CI run still cannot prove PS4 installation, firmware compatibility, native PRX loading, on-console inference or performance.

## OrbisAI 4.0.0 work

The `release/4.0.0` branch is based on the latest integrated 3.2.0 release. Its first changes address a confirmed UI responsiveness defect: checking native model readiness previously acquired the same managed lock held throughout inference, so diagnostics/status reads could wait for the full generation call. The UI now reads an atomic readiness snapshot that is updated during validated model load, unload, cancellation, and disposal.

Diagnostics also adds an **AI Self-Test** action. It runs one small local chat-template/inference check against the active model, requires the test marker in the response, reports pass/failure and elapsed time, and does not append a test conversation to history. It shares the normal single inference worker and Stop cancellation path.

The 4.0.0 branch must pass its managed, native, real-model, cross-build, and package workflows before it is considered build-validated. A successful CI run still does not prove installation, firmware compatibility, graphics/controller behavior, or inference on physical PS4 hardware.

## Project goals

The project is guided by a few practical goals:

- **Offline operation:** inference should happen locally after the required application and model files are present.
- **No API key:** users should not need to create or paste a provider key to chat with the local model.
- **No mandatory login:** the application is intended to open without an account or authentication flow.
- **PS4-first design:** memory, CPU use, storage, and input handling must be considered against real console constraints.
- **Controller usability:** core navigation and chat actions should be reachable with a DualShock 4.
- **Small-model focus:** begin with a compact model candidate and measure real behavior before considering larger models.
- **Clear status reporting:** distinguish implemented host-side components from features that still need console integration.
- **Maintainable structure:** keep engine integration, model configuration, interface state, storage, and validation work separated.

## What OrbisAI is — and is not

OrbisAI is intended to be a self-contained local assistant for a compatible PS4 environment. It is not a cloud-chat client, a remote API wrapper, or a front end that silently forwards prompts to another service.

The repository integrates the OrbisGL application, model-aware llama.cpp backend, three-model catalog/import path, configurable verified model-library root, native PRX cross-build, host/managed validation, offline tools, storage and diagnostics screens, and an unsigned 2.0.0 PKG pipeline. The three external GGUF artifacts have immutable repository revisions, exact file sizes and SHA-256 pins. CI downloads, verifies and smoke-tests all three real models on a host, including cancellation/reset; physical PS4 boot, PRX loading and on-console inference remain unverified.

OrbisAI does not currently claim to provide:
- A signed or physically tested retail-installable PKG. CI has produced an unsigned 2.0.0 package and validated its header/size, but installation and launch on physical hardware remain unverified.
- A real-console-verified llama.cpp runtime or local model inference.
- Bundled Orbis Nano, Orbis Lite or Orbis Plus GGUF weights.
- Confirmed inference speed, memory consumption or thermal behavior on a PS4.
- A physical-console-verified model runtime, firmware validation or performance result.

These items are future engineering work, not features that should be assumed to exist.

## Target platform and technical direction

| Area | Current direction |
| --- | --- |
| Target platform | PlayStation 4 (Orbis OS) |
| Primary interaction | DualShock 4 controller |
| Inference engine candidate | llama.cpp |
| Model candidates | Orbis Nano (SmolLM2 360M), Orbis Lite (Qwen3 0.6B), Orbis Plus (Qwen2.5 1.5B), GGUF |
| Initial execution profile | Conservative, CPU-first |
| Network requirement at runtime | None intended |
| Authentication | No account or login intended |
| Conversation storage | ORBA v1 managed store + PS4 Savedata adapter source; console behavior unverified |
| Main language areas | C and C++ for native components; build scripts and documentation around them |

The table describes the integrated source architecture. A successful host or cross-build is not a claim that the complete application has been verified on a physical PS4.

## Architecture at a glance

The project is separated into components so each area can be developed and validated without pretending that the whole application is complete.

### 1. Inference engine

The engine work uses [llama.cpp](https://github.com/ggml-org/llama.cpp) as the upstream inference foundation. The upstream repository is pinned as a Git submodule so that the source revision used by the project is explicit and reproducible.

The current integration includes a CMake wrapper and a platform-porting checklist. The wrapper has now been cross-compiled with the pinned OpenOrbis SDK in GitHub Actions. The resulting native inference PRX was produced and its exported C ABI symbols were checked in the build log. This validates the cross-build and link step, not runtime loading or inference on a physical PS4.

The engine branch is intended to keep platform-specific configuration separate from upstream source. This makes it easier to review local changes and update the pinned upstream revision deliberately rather than copying an unknown snapshot into the repository.

### 2. Model configuration

The OrbisAI 2.0.0 model catalog defines three local assistant identities: **Orbis Nano** (SmolLM2 360M Instruct), **Orbis Lite** (Qwen3 0.6B), and **Orbis Plus** (Qwen2.5 1.5B Instruct). Each uses Q4_K_M. The manifest and managed catalog pin the exact GGUF repository revision, filename, byte size and LFS SHA-256 for each artifact.

The three GGUF weights are not stored in Git history. The packaging workflow downloads them from immutable pinned source revisions, verifies exact byte sizes and SHA-256 values, and bundles all three inside the same PKG under /app0/models. The weights alone total 1,740,859,392 bytes (about 1.62 GiB); the final package size is recorded only after the bundled build completes.

Each exact pinned GGUF has been downloaded, SHA-256 verified and smoke-tested with llama.cpp on a host. The bundled app verifies the selected file from /app0/models and loads it through the native PRX. A successful host test does not establish that the PRX or model will run within the memory/performance limits of a physical PS4.
3. Record a checksum so the file can be verified.
4. Confirm that the selected engine build can load that file.
5. Measure memory use and generation speed on the target console.
6. Check output quality for ordinary short prompts and longer conversations.

No performance target should be promised until those checks have been performed on real hardware.

### 3. Controller interface foundation

The controller feature branch defines a platform-neutral chat navigation state and a proposed DualShock 4 action map. The current mapping is:

| Controller input | Intended action |
| --- | --- |
| D-pad | Move through selectable interface items |
| Cross | Confirm or activate the selected item |
| Circle | Go back or close the current sub-view |
| Square | Stop an active generation |
| Triangle | Start a new conversation |
| Options | Open settings |
| L1 / R1 | Move through chat content or scroll sections |

The OrbisGL application now provides rendered controller navigation, focus links, text-entry fields, the PS4 on-screen keyboard path, and full-screen chat/history/model/settings/about screens. These compile in CI but still need end-to-end testing on the target console.

The interface should keep essential actions discoverable and avoid requiring a touchscreen. The OrbisGL shell uses its PS4 text-box/on-screen-keyboard path for the composer, but real-console text entry still needs validation.

### 4. OrbisGL application interface

The feature/orbisgl-ui branch adds the first rendered application shell using [OrbisGL](https://github.com/marcussacana/OrbisGL), pinned as a Git submodule. It targets a 16:9, 1920×1080 layout with rounded cards, a workspace sidebar, chat transcript/composer, History, Model Center, Settings, About, and exit confirmation screens. It uses OrbisGL's DualShock 4 focus navigation and PS4 text-box path.

The branch also references [Ps4-UI](https://github.com/d4v1-sudo/Ps4-UI) as visual inspiration only. That project is an HTML/CSS/JavaScript browser recreation; its browser implementation is not copied into the native OrbisGL app. License notices for both projects are retained under LICENSES/.

The supplied logo source is stored at `assets/orbisai-logo.jpg.base64` and embedded into the C# application. CI also generates and validates the package-ready 512×512 `sce_sys/icon0.png` asset from that exact logo.

The managed application includes a local conversation store, PS4 Savedata, history management, a bundled-model selector/loader, the native llama.cpp P/Invoke backend, offline tools, conversation archive import/export, diagnostics and settings. The shipped app project does not include a model-import workflow. Model Center selects one of the three model files already located in /app0/models; the runtime hashes the file before native loading. Orbis Nano loads automatically on startup; Lite and Plus can be selected and loaded from the same package. Only one model is resident in memory at a time. Physical PS4 PRX loading and inference remain unverified.

OrbisGL's PS4 route depends on a Mono runtime integration. The related PS4-OpenOrbis-Mono README reports tests on firmware 6.72 and 9.00 only; this does not establish compatibility with firmware 14.00. An unsigned 2.0.0 PKG is available from CI; physical-console installation and testing are still required. See docs/orbisgl-integration.md and docs/ui-attributions.md.

### 5. Local conversation storage

The storage component defines a versioned binary format for conversation and message data. The portable C++ codec and a managed C# implementation share the ORBA v1 layout. The OrbisGL UI connects the managed store to a PS4 Savedata mount and exposes a local history browser. All PS4 filesystem behavior still requires console testing.

Current format limits include:
- Conversation titles: up to 120 bytes.
- Messages per conversation: up to 512.
- Individual message text: up to 16 KiB.
- Total message text in one serialized conversation: up to 2 MiB.

The codec checks the format magic and version, validates message roles, and rejects truncated records, invalid sizes, and unexpected trailing data. Host-side tests cover serialization round-trips and several invalid-input cases.

The managed store writes per-conversation ORBA files, uses same-directory temporary and backup files for interrupted-write recovery, and maintains a checksummed rebuildable history index. The History UI reads lightweight summaries and loads message bodies only when text search or opening a conversation requires them. Host tests cover missing/corrupt index reconstruction; actual power-loss behavior on the PS4 Savedata filesystem remains part of console validation.

## Repository structure

| Area | Responsibility |
| --- | --- |
| `app/OrbisAI.UI/` | OrbisGL TV application, model import/runtime UI, conversation store, offline tools, storage and diagnostics screens |
| `engine/` and `include/` | llama.cpp integration, native ABI, host tests and PS4 PRX build |
| `models/` | Model catalog, manifest, GGUF import policy and metadata validation |
| `config/` | Versioned 16:9 UI defaults and local runtime defaults |
| `src/storage/` | Portable ORBA conversation codec and storage components |
| `tests/` | Model import, settings, archive, deterministic tool, controller and native regression tests |
| `package/` | PS4 package scripts, Mono template staging, native module and package documentation |
| `assets/` | Supplied OrbisAI logo source embedded by the application |
| `third_party/` | Pinned llama.cpp and OrbisGL sources |
| `scripts/` and `tools/` | Build, packaging, model-manifest and validation helpers |
| `docs/` | Architecture, workflow, release and hardware validation documentation |
| `.github/workflows/` | Automated host, managed, PRX and final PKG workflows |

The application UI includes Chat, Conversations, bundled Models, Storage, Tools, Diagnostics, Settings and About. The 1920×1080 16:9 landscape layout is designed for DualShock 4 navigation. Actual TV overscan, frame pacing and focus behavior still require physical-console validation.

## Development branches

OrbisAI 2.0.0 work is organized into dedicated branches with `release/2.0.0` as the integration target. See [the branch map](docs/branches/README.md) and [the 2.0.0 roadmap](docs/roadmap/2.0.0.md).

| Branch | Responsibility |
| --- | --- |
| [`release/2.0.0`](../../tree/release/2.0.0) | Integration and release gate |
| [`feature/2.0.0/engine`](../../tree/feature/2.0.0/engine) | llama.cpp port, native ABI, token streaming and cancellation |
| [`feature/2.0.0/models`](../../tree/feature/2.0.0/models) | Orbis Nano/Lite/Plus catalog, import and integrity |
| [`feature/2.0.0/runtime`](../../tree/feature/2.0.0/runtime) | Managed/native lifecycle and safe model switching |
| [`feature/2.0.0/storage`](../../tree/feature/2.0.0/storage) | Local conversations, exports, backups and storage safety |
| [`feature/2.0.0/controller-ui`](../../tree/feature/2.0.0/controller-ui) | Polished 16:9 TV UI and DualShock 4 navigation |
| [`feature/2.0.0/tools`](../../tree/feature/2.0.0/tools) | Built-in offline assistant tools |
| [`ci/2.0.0-validation`](../../tree/ci/2.0.0-validation) | Host/managed validation and release checks |

The older `engine/llama-cpp-orbis`, `feature/model-smollm2`, `feature/controller-ui`, `feature/local-storage`, and `ci/ps4-validation` branches are retained as v1 engineering history. New 2.0.0 work belongs in the dedicated branches above.

## Build and validation

### Current host-side checks

Portable components are intended to be checked on a regular development machine before console integration. The storage codec and controller state tests have been compiled and run with a strict C++17 compiler configuration:

```sh
c++ -std=c++17 -Wall -Wextra -Werror -pedantic
```

The recorded host-side test results include:

- `conversation codec tests passed`
- `controller state tests passed`

These tests validate portable C++ paths. On the integrated 2.0.0 source branch, GitHub Actions also passed the model catalog/import tests, managed OrbisGL application build, managed storage/settings tests, native llama.cpp host build, OpenOrbis PRX cross-build and unsigned PKG assembly. A dedicated release-branch job downloaded and verified all three real GGUF files and passed host-side model load, chat formatting, generation, cancellation/reset and unload. CI still does not validate PS4 system calls, actual PRX loading, Orbis graphics, controller hardware or inference on a physical console.

### Validation scripts

The validation branch contains scripts intended to check different parts of the development setup:

- `scripts/verify-engine-submodule.sh` checks that the expected engine submodule is present.
- `scripts/run-storage-tests.sh` runs the portable conversation codec tests.
- `scripts/run-controller-tests.sh` runs the controller-state tests.
- `scripts/check-openorbis-env.sh` checks for parts of an OpenOrbis development environment.\n- `scripts/verify-orbisgl-ui.sh` checks the OrbisGL submodule and UI asset paths; it does not by itself compile the C# app or validate PS4 runtime support.
- `scripts/patch-orbisgl-net45.ps1` applies a narrow compatibility patch to the pinned ImageSharp revision for the legacy .NET 4.5 UI build.
- `tools/validate-model-manifest.py` validates the model manifest structure.

Run shell scripts through `sh` where needed:

```sh
sh scripts/verify-engine-submodule.sh
sh scripts/run-storage-tests.sh
sh scripts/run-controller-tests.sh
sh scripts/check-openorbis-env.sh
python3 tools/validate-model-manifest.py
```

The commands above describe the validation helpers in the development work. Their presence does not guarantee that every environment check will pass on every machine. Read the script output and the validation documentation before interpreting a result.

### PS4 build status

The llama.cpp native PRX has been cross-compiled with the pinned OpenOrbis SDK, and the 2.0.0 packaging workflow assembled an unsigned PKG with the PS4-OpenOrbis-Mono 2.0 template. CI also builds the PS4-configured managed application and runs host/model/storage/controller tests. This verifies source compilation and package assembly, not native module loading, firmware compatibility, app launch, controller input, or inference on a physical PS4.

When reporting build status, keep these categories separate:

- **Host tests:** portable C++ components compiled and tested on a development computer.
- **Host engine build:** llama.cpp native inference bridge and cancellation regression tests pass in the 2.0.0 validation workflow.
- **Managed UI build:** Windows CI compiles the OrbisGL app and runs managed conversation, model-import, settings, archive and deterministic built-in-tool tests.
- **Native PRX cross-build:** passed in GitHub Actions; loading the PRX on physical PS4 hardware remains unverified.
- **Mono runtime compatibility on firmware 14.00:** not yet verified.
- **Console runtime:** not yet verified.
- **PKG installation and launch:** not yet verified.
- **Local model inference on PS4:** not yet verified.

## Intended user experience

The eventual application should feel like a straightforward console utility rather than a complicated development tool.

The current application provides these local-only surfaces:

1. Chat with a bundled local model; Orbis Nano is loaded automatically after startup.
2. Browse, search, open, rename and delete locally saved conversations.
3. Import and export ORBA conversation archives through a user-entered path on mounted storage; this is chat-history backup/restore, not model installation.
4. Select Orbis Nano, Orbis Lite or Orbis Plus and load one model at a time.
5. Use a deterministic offline calculator without loading a model.
6. Run summarization, translation, writing assistance and code explanation through the active local model.
7. Review local runtime/storage diagnostics and configure inference limits.
8. Stop local generation with the controller and exit through the confirmation flow.

These UI and host-side code paths are implemented and compiled by CI. A complete end-to-end run on a physical PS4 is not yet verified.

## Privacy and network behavior

The design goal is local-first operation. Prompts, generated responses, model loading, and conversation storage are intended to remain on the console.

The intended runtime should not:
- Require a provider API key.
- Require account registration or login.
- Send prompts to a hosted inference provider.
- Depend on a remote server to generate responses.
- Require an internet connection for normal local inference.

The project may use network access during development to obtain source code or dependencies. That is separate from the intended behavior of the finished application. Any future feature that introduces networking would need to be clearly documented and must not silently change the offline-only design.

## Performance and resource considerations

A PS4 is not a desktop workstation. Model size alone does not determine whether inference will be practical. Memory available to the application, model quantization, context length, tokenizer behavior, CPU implementation, thread scheduling, and the cost of the surrounding interface all affect the result.

For that reason, OrbisAI is taking a measurement-first approach:

- Start with a compact model candidate.
- Keep initial context settings conservative.
- Avoid allocating large buffers without a clear need.
- Measure peak memory use during model loading and generation.
- Measure prompt processing and token generation separately.
- Check whether the application remains responsive while generating.
- Test repeated prompts, long conversations, and clean shutdown.
- Record the exact console, build, model file, and settings used for each result.

Until these measurements exist, the project should not advertise a particular tokens-per-second figure, a guaranteed frame rate, or a promise that a specific model will run smoothly.

## Roadmap

The following sequence describes the engineering work needed to move from the current foundation toward a usable console application.

### Phase 1 — Stabilize the foundation
- Keep the upstream engine revision pinned.
- Make host-side tests repeatable.
- Review branch changes for portability and memory safety.
- Keep model metadata separate from model weights.
- Document the exact development environment.

### Phase 2 — Establish the Orbis target
- Select and verify the supported Orbis toolchain.
- Add a minimal native application entry point.
- Confirm the correct build and link settings.
- Add platform logging and error reporting.
- Produce a minimal target artifact and verify launch on compatible hardware.

### Phase 3 — Connect local inference
- Complete the engine port needed by the selected toolchain.
- Load a real, verified GGUF model from local storage.
- Handle model-load errors and insufficient-memory conditions.
- Run a short prompt through the full inference path.
- Measure resource use and generation behavior on the console.

### Phase 4 — Build the controller-first application
- Implement the rendered chat screen.
- Connect real controller input events to navigation state.
- Add prompt entry and text editing.
- Show generation progress and a reliable stop action.
- Make settings and error states accessible without a touchscreen.

### Phase 5 — Complete local persistence
- Connect the codec to console file operations.
- Add safe save and replacement behavior.
- Add a conversation list with create, open, rename, and delete actions.
- Test interrupted writes and malformed saved data.
- Keep storage limits visible and predictable.

### Phase 6 — Package and validate
- Package the application and the legally distributable model assets.
- Document model attribution and license terms.
- Verify installation and launch on the target environment.
- Test offline behavior with network access unavailable.
- Publish only results that have been reproduced on real hardware.

## Contributing

Contributions should be focused, testable, and consistent with the offline PS4 direction.

Before making a change:
1. Check the current branch and inspect the relevant source files.
2. Read the existing documentation and tests.
3. Confirm which toolchain and dependencies the change actually uses.
4. Avoid assuming that desktop behavior automatically applies to Orbis.

When submitting a change:
- Explain the problem it solves.
- Keep unrelated refactors out of the same change.
- Add or update tests for portable behavior.
- Include the exact commands used for validation.
- State clearly whether validation was performed on a host computer or on a PS4.
- Do not describe scaffolding as a finished feature.
- Do not add placeholder model files that could be mistaken for real weights.

Useful contributions include platform research, reproducible build fixes, defensive parsing, controller navigation improvements, storage reliability, documentation corrections, and measured performance reports.

## Reporting bugs

When reporting a problem, include as much non-sensitive technical context as possible:

- Repository branch and commit.
- Operating system and development toolchain.
- Exact build or test command.
- Complete error message or relevant log excerpt.
- Whether the issue occurred on a host computer or on a PS4.
- For model issues, the model filename, format, quantization, and checksum if available.
- Steps that reproduce the problem.

Do not include account credentials, private keys, or other secrets in an issue.

## Licensing and third-party components

OrbisAI integrates upstream open-source work and may eventually distribute model files. Each component has its own license and attribution requirements.

The llama.cpp source remains an upstream submodule and should be reviewed under its own license and notices. OrbisGL is included as an MIT-licensed submodule, and Ps4-UI is referenced for visual inspiration only; their notices are kept under LICENSES/. The external model artifacts now have pinned source revisions and file checksums; preserve the upstream model cards and Apache-2.0 notices when copying or redistributing them. Do not assume that availability for download automatically grants permission to bundle or redistribute a model.

A final release should include a clear inventory of third-party code and assets, along with the applicable notices.

## Frequently asked questions

### Does OrbisAI need an API key?
No API key is intended for local inference. The goal is to run the model on the console rather than send prompts to a hosted AI provider.

### Do I need to create an account?
No. Mandatory account registration or login is not part of the intended application flow.

### Does it need internet access?
Normal inference is intended to work offline once the application and model files are installed. Development and initial file acquisition may require a separate internet-connected computer.

### Is the PS4 version finished?
No. The 2.0.0 model-aware app/backend, native PRX cross-build, unsigned PKG pipeline and host-side inference smoke tests are CI-validated. Physical-console installation, firmware/runtime compatibility, launch and on-console inference remain unverified.

### Are the model weights included?
No. The three GGUF files are external downloads, but their exact repository revisions, byte sizes and SHA-256 hashes are pinned in the manifest. Run `python3 tools/download-models.py` on a connected computer to fetch and verify them.

### Is llama.cpp already running on PS4?
The native llama.cpp PRX cross-compiles with the pinned OpenOrbis toolchain, but loading it and generating a response on a physical PS4 have not yet been demonstrated.

### Will it run smoothly?
That has not been established. Performance must be measured on the target console with the exact model and settings that will ship.

### Can I use it with a controller?
The integrated OrbisGL UI includes DualShock 4 navigation, focus links and a PS4 text-entry path, and its managed build passed CI. Full controller, keyboard and TV-safe-area behavior still needs physical-console testing.

## Project principles

OrbisAI should remain useful, transparent, and realistic about what it can do. A small feature that works reliably is more valuable than a long feature list that has not been tested.

The project follows these principles:

- Local inference first.
- No mandatory login or API key.
- No hidden cloud fallback.
- Controller-first interaction.
- Conservative resource use.
- Explicit errors instead of silent failure.
- Tests for portable components.
- Hardware claims backed by measurements.
- Third-party licenses respected.
- Development status documented honestly.

## Links

- [Repository](https://github.com/worstpossibleuserlol/OrbisAi)
- [OrbisAI 2.0.0 branch map](docs/branches/README.md)
- [OrbisAI 2.0.0 roadmap](docs/roadmap/2.0.0.md)
- [OrbisAI 2.0.0 release checklist](docs/release-checklist-2.0.0.md)
- [OrbisAI 4.0.0 release checklist](docs/release-checklist-4.0.0.md)
- [OrbisAI 4.0.0 bug audit](docs/bugs/4.0.0-audit.md)
- [OrbisAI 2.0.0 baseline validation](docs/validation-2.0.0.md)
- [Engine branch](../../tree/feature/2.0.0/engine)
- [Model branch](../../tree/feature/2.0.0/models)
- [Runtime branch](../../tree/feature/2.0.0/runtime)
- [Storage branch](../../tree/feature/2.0.0/storage)
- [Controller UI branch](../../tree/feature/2.0.0/controller-ui)
- [Built-in tools branch](../../tree/feature/2.0.0/tools)
- [Validation branch](../../tree/ci/2.0.0-validation)
- [llama.cpp upstream](https://github.com/ggml-org/llama.cpp)

---

<p align="center">
  <strong>OrbisAI</strong><br />
  Local intelligence. Console-first design. No cloud required.
</p>
