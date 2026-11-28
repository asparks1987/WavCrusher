# Repository and Release Contents

The repository contains application source, tests, pinned WavPack tools, and documentation. Build products are separate: the self-contained MSI and published app are generated under `artifacts/` and are not part of GitHub's source archives.

## Root

- `README.md` â€” canonical overview and operating contract.
- `README.me` â€” compatibility pointer requested by the project owner.
- `AGENTS.md` â€” binding instructions for Codex and other coding agents.
- `CODEX_BUILD_PLAN.md` â€” phased implementation plan with gates.
- `LICENSE` â€” MIT license for WavCrusher-authored material.
- `THIRD_PARTY_NOTICES.md` â€” WavPack and dependency handling.
- `CONTRIBUTING.md`, `SECURITY.md`, `SUPPORT.md`, `CODE_OF_CONDUCT.md` â€” governance.
- `ROADMAP.md`, `CHANGELOG.md` â€” planned evolution and package history.
- Checksum files belong with the release artifacts they cover. Pinned WavPack binary hashes are listed in `third_party/wavpack/dependency.json`.

## `/docs`

A static, dependency-free marketing website plus the full product, architecture, preservation, testing, privacy, and release documentation. It can be hosted from GitHub Pages as-is.

## Application and distribution

- `src/` contains the library, player, archive workflows, filesystem adapters, and WavPack integration.
- `tests/` contains unit, integration, and end-to-end tests.
- `third_party/wavpack/` includes the pinned Windows x64 codec executables, checksums, and license.
- `build_installer.ps1` builds the self-contained MSI. GitHub Actions builds the same package for version tags.

## `/docs/codex`

Implementation prompts, a dependency-aware task graph, and a release acceptance checklist. These files complementâ€”but do not replaceâ€”the repository-level `AGENTS.md` rules.

## `/samples`

Illustrative JSON files for settings, manifests, and reports. They are examples, not frozen schemas; the normative field definitions are in `docs/MANIFEST_SPEC.md`.

## `/.github`

Issue and pull request templates, CI, GitHub Pages deployment, and Windows MSI release workflows.
