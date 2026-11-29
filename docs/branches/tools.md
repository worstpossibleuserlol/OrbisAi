# Built-in tools branch — OrbisAI 2.0.0

## Ownership

This branch owns local assistant utilities and the tool orchestration contract. It does not own inference internals, model downloads, PS4 system integrations or external service connectors.

## Integrated tools

| Tool | Execution path | Runtime requirement |
|---|---|---|
| Calculator | Deterministic local arithmetic with input and error validation | No model required |
| Summarizer | Builds a bounded summarization prompt from supplied local text/conversation | Active local model |
| Translator | Builds a translation prompt with the requested language direction | Active local model |
| Writing assistant | Builds bounded local drafting/rewrite prompts | Active local model |
| Code explanation | Explains supplied code and identifies likely issues; does not execute supplied code | Active local model |

Model-assisted tools use the already loaded local model through the runtime coordinator. They do not call cloud APIs, use provider API keys, or silently upload user content. When a model is unavailable, the app must report that requirement instead of fabricating a result.

## Safety and privacy

- No cloud APIs, API keys, mandatory account login, telemetry or external plugin marketplace.
- No arbitrary shell, executable or native-library launch from a prompt.
- No hidden file access; the user must supply the selected text or conversation through supported app flows.
- Bound input/output sizes and keep cancellation available for model-assisted requests.
- Treat generated text as a suggestion, not a guarantee of factual correctness.
- The code-explanation tool describes code; it does not execute unknown programs.

## CI evidence

The managed built-in-tool regression suite passed in release CI (14 assertions). The managed application also compiled successfully as part of the final PS4 package workflow.

## Remaining target-console checks

- Exercise each model-assisted tool using a real local model on a physical PS4.
- Verify cancellation, empty/malformed input and model-unavailable behavior on the target runtime.
- Check output readability and controller navigation across long responses.

This branch's managed logic is CI-validated; end-to-end tool behavior on a physical PS4 is not yet verified.
