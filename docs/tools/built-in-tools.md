# Built-in tools — behavior contract

| Tool | Execution | Offline requirement | Failure handling |
|---|---|---|---|
| Calculator | deterministic local parser/evaluator | no model required | reject malformed input, division by zero and overflow |
| Summarize | active local model | selected local text only | report missing model or context limit |
| Translate | active local model | local prompt only | report unsupported/uncertain language handling |
| Writing assistant | active local model | local prompt only | preserve original text until user accepts result |
| Code explanation | active local model | supplied code only; never execute it | bound input and mark uncertain analysis |
| Custom prompts | local settings storage | no network | validate size and recover malformed entries |

## Tool call lifecycle

Each invocation has an explicit tool ID, validated input, cancellation token and bounded output. The coordinator records the result locally only when the user chooses to keep it or inserts it into the current conversation. Tool failure must not erase the source text.

## UI integration

The Tools page lists available actions and explains whether a local model is required. A tool must never appear ready if its runtime requirement is unavailable. DualShock 4 can open a tool, enter/select input, cancel, review the result and return to the originating conversation.
