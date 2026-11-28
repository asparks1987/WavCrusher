# WavCrusher

**Keep the music. Lose the bulk.** WavCrusher is a free, open-source Windows player and verified lossless WAV compressor.

WavCrusher lets you play standard WavPack files directly, store large WAV collections more compactly, and recover an original WAV byte for byte. It runs locally with no account, telemetry, or audio upload.

**Created by Aryn Mikel Sparks.** WavCrusher is distributed free of charge by the project and licensed under the [MIT License](LICENSE).

[Get WavCrusher](docs/USER_GUIDE.md#1-start-the-player) | [Website](https://asparks1987.github.io/WavCrusher/) | [GitHub Releases](https://github.com/asparks1987/WavCrusher/releases) | [Browse the code](src/README.md)

This README describes the current source. Check the notes for the build you download, or build from source if a public installer is not yet listed.

## What it does

| View or action | What you can do |
|---|---|
| **Library** | Add files or folders, auto-index WAVs from a drop folder, search and sort tracks, and right-click one or many files for common actions. Missing files stay in your catalog and are detected when they return. |
| **Now Playing** | Play WAV and lossless WavPack with a live spectrogram, queue, seek, volume, mute, shuffle, repeat, and saved playlists. |
| **Library compression** | Keep the WAV with **Compress a copy**, or confirm **Compress & replace WAV** to keep a verified, directly playable `.wv` in the same folder and permanently remove the WAV after verification. |
| **Restore original WAV** | Decode a standalone `.wv` without replacing an existing file. Use recorded archive and original WAV hashes when available. |
| **Archive & Restore** | Scan a folder tree, compress multiple WAVs in parallel with bounded workers, and create a verified `.tar.gz` with a manifest. Track progress, original paths, before-and-after sizes, and ratios; restore to a new folder or recorded locations. |

Playback supports mono and stereo PCM WAV and pure-lossless WavPack through **32-bit integer or IEEE float at 48 kHz**. It decodes in bounded blocks without creating a temporary WAV. The app displays the source and Windows shared-mix formats separately; a 32-bit source does not imply native 32-bit hardware output.

On suitable collections, earlier runs landed around **30-50% of the original WAV size**. This is an observed range, not a guarantee. Use the original and compressed byte counts displayed for each track. If you replace originals to reclaim disk space, keep a separate verified backup.

## Get started

The reference platform is Windows 10/11 x64. If a release offers a self-contained MSI, it includes the .NET runtime and pinned WavPack tools. To run the current source using the .NET 10 SDK:

```powershell
dotnet build WavCrusher.sln
dotnet run --project src/WavCrusher.WinForms --no-build
```

For a self-contained MSI, run `.\build_installer.ps1` and enter a build version when prompted. Setup shows the MIT agreement, lets you choose the install directory, and adds Start menu maintenance and uninstall shortcuts. Uninstall keeps your library data unless you select the optional cleanup in WavCrusher Setup; audio and the auto-add folder are always kept. See the [release guide](docs/RELEASE_AND_PACKAGING.md).

## What verified means

1. WavCrusher hashes the complete source WAV with SHA-256.
2. The pinned WavPack encoder produces a temporary pure-lossless archive.
3. WavCrusher restores the candidate to scratch space without changing its WAV wrapper.
4. It compares the original and restored lengths and SHA-256 hashes before publishing a verified `.wv`.

This compares the whole file, not only the decoded samples. A verified folder backup also requires extracting the completed `.tar.gz` and comparing the payload.

The app does not overwrite existing outputs and keeps sources by default. **Compress & replace WAV** requires confirmation, saved verification evidence, and a final recheck of the source and published `.wv`. Folder backups require non-overlapping source and output trees. Their separate, off-by-default cleanup checkbox requires verification of each `.wv`, validation of the final package, and a source hash recheck. Keep redundant backups and do a restore drill before either permanent removal workflow. See the [archive safety specification](docs/ARCHIVE_SAFETY_SPEC.md).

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
- [Release and packaging](docs/RELEASE_AND_PACKAGING.md), [release notes](docs/RELEASE_NOTES.md), and [experimental float codec](docs/implementation/FLOAT_INTEGER_HEAD_EXPERIMENTS.md)

## Find your way around the repository

| Start here | What you will find |
|---|---|
| [Source map](src/README.md) | Entry points for the player, library, compression, and package restore. |
| [Tests](tests) | Unit, filesystem, WavPack integration, and end-to-end checks. |
| [Docs and website](docs/README.md) | User guides, archive safety, design notes, and the static Pages site. |
| [Bundled WavPack](third_party/wavpack) | Pinned Windows x64 tools, provenance, and upstream license. |
| [GitHub workflows](.github/workflows) | Windows build and test, Pages deployment, and draft MSI releases from tags. |

## License and credit

You can use, study, modify, and redistribute WavCrusher under the [MIT License](LICENSE), including for commercial use. Retain the copyright and permission notices when distributing copies or substantial portions. Crediting **Aryn Mikel Sparks** publicly is appreciated; it is not an additional condition beyond the license.

WavPack and other bundled components retain their own licenses. See [third-party notices](THIRD_PARTY_NOTICES.md).
