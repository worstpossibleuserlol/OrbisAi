# Local conversation storage

## ORBA v1 format

Each conversation is stored as one versioned binary record. The format is platform-neutral. The portable C++ codec is in src/storage/conversation_codec.cpp; the managed UI implementation is app/OrbisAI.UI/ConversationStore.cs.

The ORBA v1 record contains:

1. Four-byte magic: ORBA.
2. 16-bit little-endian format version.
3. 64-bit little-endian conversation ID.
4. 64-bit little-endian Unix update timestamp.
5. 16-bit little-endian UTF-8 title length.
6. 16-bit little-endian message count.
7. UTF-8 title bytes.
8. For each message: one-byte role, 32-bit little-endian UTF-8 byte length, then message bytes.

## Defensive limits

- Conversation title: 120 UTF-8 bytes maximum.
- Messages per conversation: 512 maximum.
- Individual message text: 16 KiB maximum.
- Total title and message text: 2 MiB maximum.
- Invalid role values, truncated records, incorrect magic/version, oversized fields, invalid UTF-8, and trailing data are rejected.

## Managed conversation store

ConversationStore.cs implements create, list, load, save, rename, and delete. It writes a full conversation record per .orba file. The store uses a temporary file and a same-directory backup during replacement; on startup it restores an orphaned backup when the main file is missing and removes abandoned temporary files.

The managed test project tests:
- ORBA magic and version fields.
- Message roles, IDs, titles and UTF-8 round trips.
- Conversation listing and rename.
- UTF-8 title truncation without splitting a surrogate pair.
- Oversized-message rejection.
- Corrupt-file reporting without hiding valid conversations.
- Recovery from an interrupted replacement backup.
- Delete and missing-file behavior.

## PS4 Savedata adapter

Ps4ConversationStorage.cs uses OrbisGL's OrbisSaveManager and OrbisSaveData to create or open the ORBISAI save slot. It creates a conversations directory beneath the mounted save-data path and exposes a ConversationStore to the UI. The current adapter reserves 16 MiB for conversation data.

The GGUF model does not belong in that 16 MiB conversation save slot. Model files must be installed in a separate local path with sufficient space.

## Validation boundary

The managed format and filesystem paths are source-implemented. The test suite is designed to run on a Windows host, not on the PS4 Savedata filesystem. Directory semantics, quota handling, save-data creation/opening, temporary-file replacement, power-loss recovery, and unmount behavior must still be tested on the target console. A production history index and migration policy for future schema versions are also remaining work.
