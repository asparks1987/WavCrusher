# WavCrusher source map

WavCrusher is a Windows desktop app with three main workflows: play tracks from the library, compress or restore individual files, and back up or restore a folder package. The [root README](../README.md) explains how to run it.

## Start with the feature you want to follow

| Feature | Read in this order |
|---|---|
| App startup | [Program.cs](WavCrusher.WinForms/Program.cs) starts the main form or the experimental float preview. |
| Library and playlists | [Form1.Player.cs](WavCrusher.WinForms/Form1.Player.cs) owns the Library and Now Playing views. [MusicLibrary.cs](WavCrusher.WinForms/Playback/MusicLibrary.cs) persists the local catalog, playlists, and verification evidence. |
| Library import and menus | [Form1.LibraryInbox.cs](WavCrusher.WinForms/Form1.LibraryInbox.cs) handles auto-add and missing files; [Form1.LibraryContextMenu.cs](WavCrusher.WinForms/Form1.LibraryContextMenu.cs) handles multi-track actions. |
| Audio playback | [PcmSource.cs](WavCrusher.WavPack/Playback/PcmSource.cs) reads WAV or streams WavPack. [WasapiPlayback.cs](WavCrusher.WinForms/Playback/WasapiPlayback.cs) queues decoded blocks and owns Windows audio output. |
| Individual compression and restore | `RunLibraryJobAsync` in [Form1.Player.cs](WavCrusher.WinForms/Form1.Player.cs) coordinates jobs. [WavPackCliCompressor.cs](WavCrusher.WavPack/WavPackCliCompressor.cs) encodes and verifies output. [VerifiedLibraryReplacement.cs](WavCrusher.WinForms/Playback/VerifiedLibraryReplacement.cs) gates optional source removal. |
| Folder backup and recovery | `RunArchiveAsync`, `VerifyTarGzPackageAsync`, and `RunRestoreAsync` in [Form1.cs](WavCrusher.WinForms/Form1.cs) implement the package flow. [FileSystemWaveFileScanner.cs](WavCrusher.Infrastructure/Scanning/FileSystemWaveFileScanner.cs) scans sources, and [TarballArchiveManifest.cs](WavCrusher.Application/Archiving/TarballArchiveManifest.cs) defines the manifest records. |
| Experimental float codec | [IndexedFloat](WavCrusher.WavPack/IndexedFloat) and [IndexedFloatPreviewForm.cs](WavCrusher.WinForms/IndexedFloatPreviewForm.cs) implement the opt-in `.wfblab` preview. It is not the standard WavPack library or package path. |

## Project boundaries

- [Domain](WavCrusher.Domain) holds value types and rules for paths, hashes, and archive profiles.
- [Application](WavCrusher.Application) defines request/result records and ports used by the UI, scanner, and compressor.
- [Infrastructure](WavCrusher.Infrastructure) implements filesystem scanning.
- [WavPack](WavCrusher.WavPack) wraps the pinned CLI tools and streams decoded audio. Tool provenance and checksums are under [third_party/wavpack](../third_party/wavpack).
- [WinForms](WavCrusher.WinForms) owns the desktop workflows, local catalog, and Windows audio output.

For checks, start in [tests](../tests), especially the [WavPack integration tests](../tests/WavCrusher.WavPack.IntegrationTests) and [end-to-end tests](../tests/WavCrusher.EndToEndTests). Read the [archive safety specification](../docs/ARCHIVE_SAFETY_SPEC.md) before changing verification, restore, or source cleanup. The [release guide](../docs/RELEASE_AND_PACKAGING.md) explains the installer and GitHub workflows.
