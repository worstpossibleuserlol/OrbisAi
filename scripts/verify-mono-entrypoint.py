#!/usr/bin/env python3
"""Ensure the managed assembly has the exact entrypoint used by the Mono launcher."""

from pathlib import Path
import re
import sys

source = Path(__file__).resolve().parents[1] / "app/OrbisAI.UI/Program.cs"
text = source.read_text(encoding="utf-8")

class_match = re.search(r"public\s+static\s+class\s+Program\b(?P<body>[\s\S]*?)\n\s*}\s*\n}", text)
if not class_match:
    print("Orbis.Program class not found.", file=sys.stderr)
    raise SystemExit(1)

body = class_match.group("body")
if not re.search(r"public\s+static\s+void\s+Main\s*\(\s*\)", body):
    print("Mono launcher requires Orbis.Program.Main() with zero parameters.", file=sys.stderr)
    raise SystemExit(1)

if re.search(r"public\s+static\s+void\s+Main\s*\(\s*string\s*\[\s*\]\s+\w+\s*\)", body):
    print("Main(string[]) is not the launcher entrypoint.", file=sys.stderr)
    raise SystemExit(1)

print("Mono entrypoint verified: Orbis.Program.Main()")
