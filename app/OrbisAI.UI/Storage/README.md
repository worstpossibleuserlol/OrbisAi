# Managed storage module

This module will extract conversation persistence and local data operations from the UI application.

Planned components:

- `ConversationRepository`: list, create, read, update, rename and delete records.
- `ConversationIndex`: rebuildable title/timestamp/message-count index.
- `ConversationSearch`: bounded local search.
- `ConversationImportExport`: versioned portable archive handling.
- `AtomicFileWriter`: same-volume replacement and recovery helpers.
- `StorageUsage`: actual file/capacity reporting where platform APIs permit.

Keep ORBA v1 compatibility until a versioned migration is tested. Model binaries are not stored in the conversation repository or the 16 MiB Savedata area.
