# Local model import

The model importer is responsible for safely placing a user-supplied model file in the supported model-library location.

1. Ask the user to choose a local GGUF file or supported source using an explicit action.
2. Check free space and reserve temporary capacity before copying.
3. Copy into a same-volume staging file.
4. Verify exact expected size when known, GGUF header/metadata and SHA-256.
5. Check the model architecture and chat-template metadata against the engine.
6. Atomically promote the validated file and update catalog state.
7. Remove temporary files after success; preserve the previous valid file after failure.

There is no automatic model download. An interrupted or invalid import must never be shown as Ready or overwrite a previously verified model. Do not use the 16 MiB conversation Savedata mount for GGUF files.
