# OrbisAI 2.0.0 branch map

All 2.0.0 work starts from the integrated OrbisGL application baseline at `d241d428dd7c59228a3bbbbb6437e6b8de8a9063`. The 2.0.0 branches are deliberately separated by ownership; they are not copies of the old v1 prototype branches.

## Active branches

| Branch | Owns | Main deliverables |
|---|---|---|
| `release/2.0.0` | Integration and release gate | coherent application, release checklist, integration reviews |
| `feature/2.0.0/engine` | Native inference engine | pinned llama.cpp integration, Orbis portability, stable native ABI |
| `feature/2.0.0/models` | Model catalog and model files | three model identities, manifest, import and integrity rules |
| `feature/2.0.0/runtime` | Managed/native runtime lifecycle | load/unload/switch, cancellation, diagnostics, memory policy |
| `feature/2.0.0/storage` | Persistent user data | conversation database, export/import, recovery, storage accounting |
| `feature/2.0.0/controller-ui` | OrbisGL TV interface | 16:9 screens, controller focus, PS4 profile and accessibility |
| `feature/2.0.0/tools` | Local assistant tools | calculator, writing, summaries, translation and code explanation |
| `ci/2.0.0-validation` | Automated validation and packaging | tests, workflow gates, PKG checks, build provenance |

## Merge order

1. Engine publishes and tests its native ABI contract.
2. Models publishes the versioned catalog, file integrity requirements and prompt-template metadata.
3. Runtime connects the model catalog to native engine lifecycle and safe model switching.
4. Storage provides durable conversations, exports and measured capacity handling.
5. Controller UI consumes stable runtime/storage interfaces and completes the TV interaction flow.
6. Tools integrate through the assistant orchestration layer without requiring network access or third-party in-app plugins.
7. CI validates the integrated release branch and produces a traceable package artifact.

The order is a dependency guide, not permission to merge an unreviewed branch. Cross-cutting interface changes require an explicit contract update and coordinated review.

## Branch rules

- Keep `main` as the default branch and do not use it as a scratch branch.
- Build and integrate 2.0.0 work on the branches above.
- Every feature branch must have a focused commit history, tests or a documented reason tests cannot yet run, and an updated scope document.
- Do not force-push shared branches. Use pull requests into `release/2.0.0`.
- Do not merge generated build outputs into source branches. Use the existing isolated artifact branches.
- Keep model weights out of Git history. Download/import them as external binary assets and verify their hashes.
- A branch being green on a host runner does not prove PS4 runtime compatibility.

## Current baseline versus completed work

The baseline already contains the OrbisGL application, native inference bridge, ORBA v1 conversation storage, controller-state helpers, model-manifest tooling and packaging workflows. These 2.0.0 branches begin by improving and separating those existing pieces; they must not replace them with empty scaffolds.

The release branch is the integration point. It does not become a release candidate until every required test and the physical-console checklist pass.
