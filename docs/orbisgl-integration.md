# OrbisGL UI integration

## Framework and references

OrbisAI's controller-first graphical shell is a C# application layer on top of the upstream OrbisGL project.

- Repository: https://github.com/marcussacana/OrbisGL
- Pinned revision: 3f871971ffdc4c32d9b6739269d780f62830ce44
- License: MIT. The upstream copyright and license notice are retained in LICENSES/OrbisGL-MIT.txt.
- OrbisGL target: .NET Framework 4.5, with ImageSharp and SharpGLES dependencies.
- Additional visual reference: https://github.com/d4v1-sudo/Ps4-UI (MIT). Its browser implementation is not bundled.

OrbisGL is included as a Git submodule at third_party/OrbisGL. Initialize nested submodules recursively.

## Interface design

The application is under app/OrbisAI.UI. It uses OrbisGL's application loop, panels, buttons, labels, text boxes, rounded-rectangle renderer, DualShock 4 listener, focus selector, and PS4 on-screen keyboard.

The custom OrbisAI layout includes:

- 16:9 landscape canvas, 1920×1080, intended for a television.
- Dark navy surfaces, blue/cyan accents, rounded panels and chat bubbles.
- Workspace navigation and a large chat area.
- Chat History, Model Center, Settings, About, and exit confirmation screens.
- D-pad and left-stick focus navigation, Cross confirm, Circle back, Square stop, Triangle new chat, and Options settings.
- The user's supplied logo source at assets/orbisai-logo.jpg.base64, embedded into the application as a managed resource.
- No touchscreen-only interaction requirement.
- Clean TV-oriented hierarchy: a compact top bar with the supplied logo/wordmark and model shortcut, a restrained left sidebar, a spacious transcript, and a fixed composer.
- Bottom-left profile control with a small profile menu for Profile, Settings, and Exit OrbisAI.
- Human-readable chat states; low-level engine diagnostics remain on the Models/About screens rather than cluttering the conversation header.

The profile lookup uses the pinned OrbisGL UserService to detect the foreground user, with the initial user as a fallback. The exposed API returns a user ID but does not provide a verified PS4 display name or avatar in this integration. The current screen therefore uses a generic PS4 user label and a neutral letter avatar; if the service is unavailable it falls back to Local profile. Do not represent these placeholders as the real PSN identity.

The Ps4-UI project is used as a high-level visual reference only. OrbisAI's rendered controls and app loop come from OrbisGL.

## Functional source integration

This branch contains source-level connections for the main application layers:

- ConversationStore.cs implements the ORBA v1 record format in managed C#. Its field order, integer widths, UTF-8 handling, and storage limits are intended to match the portable C++ codec.
- Ps4ConversationStorage.cs uses OrbisGL's OrbisSaveManager and OrbisSaveData APIs to mount the ORBISAI save slot. Per-conversation files are placed in a conversations subdirectory.
- The History screen lists, opens, renames, and deletes local conversations. New messages are autosaved through the managed store.
- engine/native/llama_backend.cpp wraps the pinned llama.cpp C API for CPU-only model loading, context setup, tokenization, sampling, generation, and cancellation.
- include/orbisai/native_inference.h defines the C ABI shared between the C++ engine and managed app.
- NativeInferenceBackend.cs loads sce_module/liborbisai_native.prx through OrbisGL's Kernel.LoadStartModule and invokes the C ABI through P/Invoke.
- Model Center accepts a local GGUF path. Model loading and generation run on worker threads; completion actions are applied from the OrbisGL draw loop so inference does not block rendering.
- The supplied logo is embedded by the UI project. A separate 512×512 sce_sys/icon0.png still needs to be generated for the final package.

These are implemented source paths, not proof of a complete PS4 runtime. The native C ABI has passed a host build, but it is not yet cross-compiled as a PS4 PRX. The GGUF weights are not included. The managed P/Invoke resolver, module loading, Savedata behavior, controller input, graphics, and model inference all require console validation.

## Model and runtime status

- SmolLM2 135M Instruct Q4_K_M remains a candidate. The model file is not bundled.
- The Model Center path is a default suggestion and can be edited with the PS4 on-screen keyboard. Copy a valid GGUF file to the PS4 separately before loading it.
- The CMake target currently builds the native inference bridge as a host-side static library for validation. A PS4 PRX build is a separate remaining task.
- The managed backend expects liborbisai_native.prx under the package's sce_module directory. That module must be built and packaged before the UI can load a model on-console.
- Generation runs in a worker thread. The native abort callback and cancel function provide a cancellation path. The PS4 timing and responsiveness of cancellation remain unmeasured.

## Runtime compatibility warning

OrbisGL's PS4 path relies on a Mono runtime integration. The related PS4-OpenOrbis-Mono README reports firmware tests on 6.72 and 9.00 only. That is not evidence of compatibility with firmware 14.00.

The target firmware, Mono bootstrap, P/Invoke resolution and native module imports therefore remain unverified. Do not describe this branch as installable on the intended console until the runtime, system-library imports, build toolchain, controller path, app launch, Savedata, and local model inference have been tested on that firmware.

Related runtime project: https://github.com/marcussacana/PS4-OpenOrbis-Mono

## Build prerequisites and test status

The managed project references OrbisGL and its submodules. Build prerequisites include a compatible .NET Framework 4.5/MSBuild environment, NuGet dependencies, recursive submodule initialization, and OpenOrbis tooling for console builds.

The Windows workflow .github/workflows/orbisgl-ui-build.yml:
- Initializes nested submodules.
- Applies a narrow compatibility patch to the pinned ImageSharp source for the legacy .NET 4.5 target.
- Installs the .NET Framework 4.5 reference assemblies.
- Restores the complete project graph.
- Builds the OrbisGL application.
- Builds and runs the managed conversation-store tests.

The host-validation workflow also checks the model manifest, portable storage/controller tests, and the native llama.cpp bridge.

A passing Windows or host build does not validate an Orbis target build. No PS4 PKG installation, firmware 14.00 launch, controller test, model load, or on-console inference result is claimed until that work has been performed.

## Remaining release requirements

1. Resolve and verify the PS4 Mono bootstrap for the intended firmware.
2. Cross-compile the engine dependencies and native inference bridge for Orbis.
3. Produce the native PRX and verify that managed P/Invoke resolves its exports after module load.
4. Bundle or install a legally distributable model file and record its checksum and license.
5. Generate the 512×512 package icon from the supplied logo.
6. Generate package metadata, runtime files, GP4, and a PKG using the actual OpenOrbis toolchain.
7. Install and launch the package on the target PS4; test navigation, OSK input, storage recovery, model load, generation, cancellation, and exit.
