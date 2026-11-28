# Changelog

This changelog records notable project changes. Version labels are chosen when preparing a release, not for individual commits. Public installers are listed on [GitHub Releases](https://github.com/asparks1987/WavCrusher/releases).

## [Unreleased]

### Documentation

- Updated the GitHub Pages homepage, download and build instructions, player and library guides, archive safety, and MSI maintenance documentation.

## [0.5.6a] - Release draft build

- Added the Windows player and local library for WAV and pure-lossless WavPack, with queue, saved playlists, a spectrogram, and 32-bit source support at up to 48 kHz.
- Added a WAV auto-add folder, missing-file detection, sortable headers, and multi-track context actions.
- Added verified standalone WavPack compression and restore, with separate confirmation for in-place WAV replacement.
- Kept verified folder packages, original-location restores, progress and size reporting, and separately gated source cleanup.
- Added self-contained MSI setup, reinstall, repair, uninstall, and optional catalog cleanup. Added a GitHub Actions workflow that creates a draft release from a version tag.
- Added an opt-in experimental float codec preview alongside the standard WavPack workflow.

See the [release notes](docs/RELEASE_NOTES.md) for scope and validation limits.
