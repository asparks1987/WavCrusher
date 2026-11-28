# WavCrusher

**Free, open-source lossless audio playback and verified WAV compression for Windows.**

WavCrusher lets you play standard WavPack files directly, store large WAV collections more compactly, and recover an original WAV byte for byte. It runs locally with no account, telemetry, or audio upload.

**Created by Aryn Mikel Sparks.** WavCrusher is distributed free of charge by the project and licensed under the [MIT License](LICENSE).

[GitHub releases](https://github.com/asparks1987/WavCrusher/releases) | [Website](docs/index.html) | [User guide](docs/USER_GUIDE.md) | [Player guide](docs/PLAYER.md)

> **Version note:** This README describes the current source tree. The v1.0.21a alpha installer predates the player. Check the notes of the release you select, or build from source to try the current features. A clean-machine MSI check is still a release gate for the player.

## What it does

| View or action | What you can do |
|---|---|
| **Library** | Add or drop WAV and WavPack files and folders, or drop WAVs into `AutomaticallyAddToWavCrusher` for automatic indexing. Search and inspect per-track sizes without changing your files. |
| **Now Playing** | Play WAV and lossless WavPack with a live spectrogram, queue, seek, volume, mute, shuffle, repeat, and saved playlists. |
| **Library compression** | Keep the WAV with **Compress a copy**, or confirm **Compress & replace WAV** to keep a verified, directly playable `.wv` in the same folder and permanently remove the WAV after verification. |
| **Restore original WAV** | Decode a standalone `.wv` without replacing an existing file. Use recorded archive and original WAV hashes when available. |
| **Archive & Restore** | Scan a folder tree, create a verified `.tar.gz` with standard `.wv` files and a manifest, and recover to a chosen folder or to the original locations. |

Playback supports mono and stereo PCM WAV and pure-lossless WavPack through **32-bit integer or IEEE float at 48 kHz**. It decodes in bounded blocks without creating a temporary WAV. The app displays the source and Windows shared-mix formats separately; a 32-bit source does not imply native 32-bit hardware output.

On suitable collections, earlier runs landed around **30-50% of the original WAV size**. This is an observed range, not a guarantee. Use the original and compressed byte counts displayed for each track. If you replace originals to reclaim disk space, keep a separate verified backup.

## Get started

The reference platform is Windows 10/11 x64. If a release offers a self-contained MSI, it includes the .NET runtime and pinned WavPack tools. To run the current source using the .NET 10 SDK:

```powershell
dotnet build WavCrusher.sln
dotnet run --project src/WavCrusher.WinForms --no-build
```

To package the app locally, run `.\buildwavcrusher.ps1` from the repository root and enter a release version when prompted. See the [release guide](docs/RELEASE_AND_PACKAGING.md) for the MSI, license, and validation requirements.

## What verified means

1. WavCrusher hashes the complete source WAV with SHA-256.
2. The pinned WavPack encoder produces a temporary pure-lossless archive.
3. WavCrusher restores the candidate to scratch space without changing its WAV wrapper.
4. It compares the original and restored lengths and SHA-256 hashes before publishing a verified `.wv`.

This compares the whole file, not only the decoded samples. A verified folder backup also requires extracting the completed `.tar.gz` and comparing the payload.

Library operations write selected files, never overwrite existing outputs, and never delete their inputs. Recursive backups require separate, non-overlapping source and output folders. An optional package-only checkbox can permanently remove verified sources after the package passes validation and the source hash is rechecked. It is off by default. Keep redundant copies and do a restore drill before removing originals. See the [archive safety specification](docs/ARCHIVE_SAFETY_SPEC.md).

## Recover without the app

A `.wv` is a standard WavPack file. The bundled or upstream decoder can recover it to a new destination. For complete-file recovery, don't force a new WAV header, output raw audio, or normalize samples.

```powershell
.\wvunpack.exe --no-overwrite "E:\Music\Track.wv" -o "D:\Recovered\Track.wav"
Get-FileHash "D:\Recovered\Track.wav" -Algorithm SHA256
```

Compare the SHA-256 with the one recorded for the original WAV, if available.

## Documentation and contributions

- [Browser-friendly guide](docs/guide.html) and [FAQ](docs/FAQ.md)
- [Player workflow, local catalog, and supported formats](docs/PLAYER.md)
- [Backup and recovery workflow](docs/USER_GUIDE.md)
- [Architecture](docs/ARCHITECTURE.md), [manifest format](docs/MANIFEST_SPEC.md), and [testing strategy](docs/TESTING_STRATEGY.md)
- [Contributing](CONTRIBUTING.md), [security](SECURITY.md), and [repository guidelines](AGENTS.md)
- [Release and packaging](docs/RELEASE_AND_PACKAGING.md) and [historical release notes](docs/RELEASE_NOTES.md)

The application is under `src/`, automated tests under `tests/`, the static GitHub Pages site under `docs/`, and the pinned codec under `third_party/wavpack/`.

## License and credit

You can use, study, modify, and redistribute WavCrusher under the [MIT License](LICENSE), including for commercial use. Retain the copyright and permission notices when distributing copies or substantial portions. Crediting **Aryn Mikel Sparks** publicly is appreciated; it is not an additional condition beyond the license.

WavPack and other bundled components retain their own licenses. See [third-party notices](THIRD_PARTY_NOTICES.md).
