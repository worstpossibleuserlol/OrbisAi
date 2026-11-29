# OrbisAI screens

Each full-screen page should own layout and screen-specific presentation only. Business logic is delegated to application services.

Planned screens:

- `ChatScreen`: transcript, composer, generation actions.
- `HistoryScreen`: recent conversations, search and item actions.
- `ModelCenterScreen`: assistant choices, import and compatibility status.
- `StorageCenterScreen`: real capacity, export/import and backups.
- `ToolsScreen`: built-in local tools.
- `SettingsScreen`: appearance, chat and runtime preferences.
- `DiagnosticsScreen`: local runtime/build diagnostics.
- `AboutScreen`: version, licenses and exit confirmation.

Every screen defines initial focus, back target, empty state, loading state and error state.
