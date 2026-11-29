# Storage branch — OrbisAI 2.0.0

## Ownership

This branch owns local conversation persistence, history indexing/search, archive import/export, backup recovery and user-data accounting.

It does not own GGUF inference, model download behavior, screen widgets or unrestricted filesystem access.

## Integrated implementation

- The ORBA v1 conversation format remains readable.
- Managed ConversationStore supports create, list, load, save, rename and delete.
- Writes use same-directory temporary/backup files and startup recovery to avoid treating an interrupted replacement as a successful save.
- A checksummed, rebuildable conversation index stores search/list metadata. Missing or corrupt index data can be reconstructed from conversation records.
- History UI provides search and conversation actions.
- ORBA archive import validates input and assigns a new conversation ID. Archive export validates the source and refuses overwrite.
- Storage Center reports actual conversation-file usage rather than a guessed total.
- Runtime settings use versioned ORBSCFG3 storage while legacy ORBSCFG1/2 settings remain readable.
- The PS4 conversation/settings area is configured as a 16 MiB Savedata allocation. Model weights are stored separately under the configured model-library root and must not be placed in this small Savedata area.
- Portable storage, managed conversation and runtime-settings tests passed in the release validation workflow.

## Data policy

- Conversation records and settings remain local.
- Never persist native pointers, model contexts or other transient runtime state in conversation records.
- Never write large model weights into Savedata.
- Do not remove a backup until its replacement is verified.
- Import/export are offline and user initiated.
- Use only paths and filesystem APIs supported by the target console environment; do not assume unrestricted HDD or USB access.

## Remaining target-console checks

1. Exercise low-space/full-storage behavior using real PS4 Savedata.
2. Verify interrupted writes, recovery and backup cleanup after controlled restart/power-loss testing.
3. Verify the configured external/model-library location is actually mounted and writable on target firmware.
4. Measure storage use for long conversations and repeated archive operations.

The host and managed tests establish portable behavior. They do not prove Savedata recovery or external-storage mounting on a physical PS4.
