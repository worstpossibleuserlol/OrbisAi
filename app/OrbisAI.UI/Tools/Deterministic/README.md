# Deterministic local tools

The calculator is the initial deterministic tool. Parse a restricted arithmetic grammar; do not use arbitrary code evaluation. Validate numeric bounds and reject malformed input, division by zero and overflow with useful messages.

Deterministic tools do not require a language model and must have unit tests for valid expressions, precedence, parentheses, negative values, invalid tokens and boundary conditions.
