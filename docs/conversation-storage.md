# Local conversation storage format

Each conversation is stored as a single versioned binary record. The codec is platform-neutral and does not perform file I/O itself; the PS4 storage layer is responsible for safe file paths and atomic replacement.

## Version 1 layout

| Field | Encoding |
|---|---|
| Magic | 4 bytes: `ORBA` |
| Version | unsigned 16-bit little-endian |
| Conversation ID | unsigned 64-bit little-endian |
| Updated-at timestamp | unsigned 64-bit little-endian |
| Title length | unsigned 16-bit little-endian |
| Message count | unsigned 16-bit little-endian |
| Title | UTF-8 bytes |
| Each message | role byte, unsigned 32-bit length, UTF-8 bytes |

## Defensive limits

- Title: 120 bytes maximum.
- Messages per conversation: 512 maximum.
- Message body: 16 KiB maximum.
- Combined title and message text: 2 MiB maximum.
- Unknown versions, invalid roles, truncated records, and trailing data are rejected.
- Failed reads leave the caller's existing Conversation unchanged.

The codec does not yet implement a multi-conversation index, crash-safe rename/replace, or PS4-specific data-directory selection. Those belong in the platform storage layer.
