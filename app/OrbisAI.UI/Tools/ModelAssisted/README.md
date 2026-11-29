# Model-assisted local tools

Summarization, translation, writing assistance and code explanation call the active local model through the runtime coordinator. They do not call an external provider.

All actions must enforce input/context limits, remain cancellable, preserve original user text and report when no compatible model is loaded. Code explanation must analyze supplied source as text and must not execute it.
