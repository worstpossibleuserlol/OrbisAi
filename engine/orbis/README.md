# Orbis platform adapter boundary

This directory is reserved for narrowly scoped Orbis-specific adaptations around the upstream llama.cpp engine. Keep upstream llama.cpp unchanged in the submodule whenever a wrapper or build option can solve the issue.

Planned responsibilities:

- Orbis-specific filesystem and file-handle compatibility, using supported APIs only.
- Platform logging and diagnostic adapters.
- Thread/runtime compatibility shims only when the pinned toolchain requires them.
- Explicit build options for the OpenOrbis target.

Do not add guessed system function names or copy desktop-only APIs into this directory. Each adapter must cite the SDK/header that provides it and include a host-testable abstraction where practical. Keep the portable engine contract in `include/orbisai/native_inference.h`.
