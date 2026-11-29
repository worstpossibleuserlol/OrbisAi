# Rebuildable conversation index

The index is a performance cache, not the authoritative store. Conversation files remain the source of truth.

On startup, validate the index header/version and referenced record IDs. If the index is absent or invalid, scan records, validate each one independently, report corrupt entries and rebuild the index through an atomic write. An index failure must not hide valid conversation files.

Index metadata is bounded to conversation ID, title, last-updated timestamp and message count. Search results must be derived from locally stored records only.
