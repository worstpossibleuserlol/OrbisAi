# Native engine regression tests

Native tests are grouped by behavior rather than by implementation file.

- `lifecycle/`: create, load, unload, repeated load and destroy semantics.
- `cancellation/`: stop, reset, cancel races and cancellation latency.
- `input-validation/`: null values, file paths, options and output capacities.
- `model-compatibility/`: GGUF metadata, architecture, tokenizer and template compatibility.
- `streaming/`: callback boundaries, UTF-8 chunks, consumer cancellation and bounded buffering.

Tests must run against a pinned llama.cpp revision. Host test success is not a physical PS4 test; hardware-only checks belong in the validation record.
