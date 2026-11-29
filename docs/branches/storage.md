# Storage branch — OrbisAI 2.0.0

## Ownership

This branch owns conversation persistence, history indexing, import/export, backup/recovery and storage accounting for user data.

It does not own GGUF inference, model download behavior, screen widgets or unrestricted filesystem access.

## Existing baseline

- Portable C++ and managed C# implementations share the ORBA v1 conversation record layout.
- The managed `ConversationStore` provides create/list/load/save/rename/delete.
- Writes use same-directory temporary and backup files with startup recovery.
- The PS4 adapter mounts a Savedata area configured to 16 MiB.
- History UI displays stored conversations; listing reads conversation files and reports corrupt entries.

## 2.0.0 work

1. Preserve ORBA v1 reading and define a versioned migration path before changing the binary format.
2. Add an index for conversation IDs, titles, timestamps and message counts so the UI does not parse every file for every refresh.
3. Add bounded search over local conversation metadata and message text.
4. Add explicit export/import with format version, validation and collision handling.
5. Add user-triggered backup and restore with atomic replacement.
6. Handle low-space and full-storage cases with clear errors and no partial success.
7. Verify interrupted-write recovery and backup cleanup on actual Savedata.
8. Track storage use from actual file metadata; do not display guessed sizes.
9. Keep large model weights outside the 16 MiB Savedata allocation used for conversations/settings.
10. Use only documented/supported PS4 application or user-selected storage APIs.

## Data policy

- Conversation and settings data remain local.
- Never store native pointers, contexts or transient runtime state in conversation records.
- Never write a model file into Savedata.
- Do not delete backups until the replacement file is verified.
- Import must reject malformed, oversized or unsupported records.
- Export/import must be offline and user initiated.

## Acceptance criteria

Portable and managed tests cover round-trip compatibility, upgrade/migration, corrupt index repair, search, export/import, duplicate IDs, low-space errors and interrupted replacement. Console validation covers real Savedata mount/unmount and power-loss recovery.
