# OrbisGL UI integration

## Selection

OrbisAI's controller-first graphical shell is implemented as a C# application layer on top of the upstream OrbisGL project.

- Repository: https://github.com/marcussacana/OrbisGL
- Pinned revision: 3f871971ffdc4c32d9b6739269d780f62830ce44
- License: MIT. The upstream copyright and license notice are retained in LICENSES/OrbisGL-MIT.txt.
- OrbisGL project target: .NET Framework 4.5, with its own ImageSharp and SharpGLES submodules.

OrbisGL is included as a Git submodule at third_party/OrbisGL. It is not copied or modified inside this repository. Initialize nested submodules recursively.

## UI implementation

The application entry point and interface are under app/OrbisAI.UI. The shell uses OrbisGL's existing application loop, panels, buttons, labels, text box, rounded-rectangle renderer, DualShock 4 listener, focus selector, and PS4 on-screen keyboard integration.

The design is a custom OrbisAI layout rather than a copied clone:

- 16:9 landscape canvas targeting 1920×1080.
- Deep navy surfaces with the blue/cyan colors from the OrbisAI mark.
- Rounded panels, navigation buttons, transcript bubbles, and composer.
- Left-side workspace navigation and a large chat area.
- Chat History, Model Center, Settings, About, and exit-confirmation screens.
- D-pad / left-stick focus navigation, Cross confirm, Circle back, Square stop, Triangle new chat, and Options settings.
- OrbisGL's PS4 text-box path is used for the system on-screen keyboard; no touchscreen-only composer is required.
- The exact supplied OrbisAI artwork is embedded in the app. A package-ready 512×512 PNG icon still needs to be generated during packaging.

## Use of other GitHub UI work

The project d4v1-sudo/Ps4-UI was reviewed as a visual reference:

- https://github.com/d4v1-sudo/Ps4-UI
- MIT license; notice retained in LICENSES/Ps4-UI-MIT.txt.
- Its own README describes it as an HTML, JavaScript, and CSS browser recreation. Its browser implementation is not bundled or treated as a native PS4 UI toolkit.
- OrbisAI uses the general console-dashboard interaction idea as design inspiration, while its actual widgets and rendering come from OrbisGL.

## Current functional boundary

This branch is a UI shell, not a finished AI client:

- The C++ conversation codec and controller-state foundations remain separate.
- A small ILocalInferenceBackend boundary is present, but the default implementation deliberately reports that the native inference engine is not connected.
- Sending a prompt shows a local status message and does not contact a server or pretend that a model generated an answer.
- Persistent conversation storage is not yet connected to the C# UI.
- The Model Center identifies SmolLM2 135M Instruct as a candidate only. Model weights are not bundled or loaded by this branch.
- The package folder is documentation-only. The PS4 icon, SFO, executable bootstrap, signed/unsigned package, and installable PKG are not produced here.

## Runtime compatibility warning

OrbisGL's documented PS4 path depends on a Mono runtime integration. The related PS4-OpenOrbis-Mono README reports testing on firmware 6.72 and 9.00 only. That is not evidence of compatibility with firmware 14.00.

The OrbisAI target firmware and the Mono bootstrap therefore remain unverified. Do not describe this branch as ready to install on a PS4 until the required runtime, system-library imports, build toolchain, controller path, and application launch have been tested on the intended firmware.

Related upstream runtime project: https://github.com/marcussacana/PS4-OpenOrbis-Mono

## Build prerequisites and current test status

The C# project references OrbisGL and its ImageSharp submodule. A local build requires a compatible Mono/.NET Framework 4.5 build environment, OpenOrbis-related tooling for the console path, and recursive submodule initialization.

Initialize the dependencies:

    git submodule update --init --recursive

The project has not been compiled in this environment: no dotnet, msbuild, xbuild, mcs, or csc executable is installed here. No PS4 build, PKG install, controller test, model load, or on-console rendering test is claimed.

Before calling the UI complete, add the native C/C++ inference bridge, connect the storage adapter, verify the Mono/Orbis runtime on the intended firmware, and perform a real-console regression pass.
