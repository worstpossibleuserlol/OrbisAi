# Host-side tests

Run `sh scripts/run-storage-tests.sh` with a C++17 compiler. The test covers round-trip serialization, truncated input, invalid magic, and oversized message rejection.

These tests validate the portable codec only. They do not test the Orbis filesystem, package installation, PS4 memory pressure, or actual-console behavior.
