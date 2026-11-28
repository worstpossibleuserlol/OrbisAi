# Engine integration notes

The application should depend on the `orbisai_llama` CMake interface target rather than reaching into ggml internals. Keep llama.cpp behind a small application-owned C++ adapter so that the UI does not own model/context lifetimes.

Initial target constraints:

1. CPU inference only; no remote endpoint and no network client.
2. A small GGUF model loaded from the PS4 local data directory.
3. Bounded context and output length.
4. Generation must run away from the render/input loop.
5. Cancellation must be checked between decode steps.
6. The UI must remain responsive while inference is running.

The first milestone is a clean toolchain configure/build. Runtime performance is a separate hardware benchmark.
