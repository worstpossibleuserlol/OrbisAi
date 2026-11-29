# Built-in tools branch — OrbisAI 2.0.0

## Ownership

This branch owns small local assistant utilities and the tool orchestration contract. It does not own model inference internals, model downloads, PS4 system integrations or external service connectors.

## Planned tools

- Calculator: deterministic arithmetic with strict input parsing and clear division/overflow errors.
- Summarizer: model-assisted summary of selected local text or a conversation.
- Translator: model-assisted translation with source/target language selection.
- Writing assistant: rewrite, outline, proofread and draft text locally.
- Code explanation: explain supplied code and identify likely issues without executing unknown programs.
- Custom instructions: user-saved local prompt presets.

## Architecture

Tools are explicit app actions exposed through the assistant coordinator. Each tool declares its input schema, output type, cancellation behavior and whether it requires the active local model.

Calculator is deterministic and must not invoke an LLM. The other language tools use the already loaded local model and clearly report when no model is available. Tool requests must not send user data over a network.

## Safety and privacy

- No cloud APIs, API keys, account logins or telemetry.
- No third-party in-app plugin marketplace.
- No arbitrary shell, executable or native library launch from a prompt.
- No hidden file access; selected text/files must be explicitly supplied by the user through supported app storage.
- Limit input and output sizes and make cancellation available.
- Treat generated answers as suggestions; the tool does not guarantee factual correctness.

## Delivery order

1. Implement deterministic calculator and unit tests.
2. Implement bounded prompt-based writing and summarization actions.
3. Add translation and code explanation using model capabilities.
4. Add local custom prompt presets and controller-first tool history.
5. Test tool routing, model-unavailable errors, cancellation and no-network behavior.

## Acceptance criteria

Every tool has host tests for input validation and failure handling. Model-assisted tools operate through the runtime coordinator, remain responsive/cancellable and function with networking disabled.
