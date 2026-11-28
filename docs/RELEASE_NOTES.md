# WavCrusher Release Notes

Check [GitHub Releases](https://github.com/asparks1987/WavCrusher/releases) for public downloads and publication status. A successful build or an unpublished draft does not mean an installer is publicly available.

## v0.5.6a: Lossless player and verified WAV compression

- Play mono and stereo WAV or pure-lossless WavPack up to 32-bit integer or 32-bit float at 48 kHz. Use the retro Now Playing deck, live spectrogram, seek, queue, shuffle, repeat, and saved playlists.
- Search and sort a local library, auto-add WAVs, and use a multi-track right-click menu. Missing files stay in the catalog and become available if they return.
- Create a smaller, playable WavPack copy, restore an original WAV, or explicitly replace a source only after full verification and final hash checks.
- Create verified `.tar.gz` backups with standard WavPack files and a manifest. Review sizes, ratios, paths, and progress; restore to a chosen folder or recorded original locations.
- The Windows x64 MSI includes the MIT agreement, an install-directory picker, automatic replacement of related MSI installs, and Start menu maintenance and uninstall shortcuts. Optional app-data cleanup leaves audio and archives alone.
- The separate experimental float preview supports compatible stereo float WAVs and `.wfblab` playback. The default library and archive format remains WavPack.

The [GitHub Actions build](https://github.com/asparks1987/WavCrusher/actions/runs/46120102477) produced `WavCrusher.Setup.0.5.6a.msi` and a draft. The build was not an end-to-end clean-machine install, repair, or uninstall test.

## v1.0.21a: Historical archive-only alpha

This archived note describes the earlier Windows archiving build, not the current player or supported download list.

This release focuses on a simple promise: make large WAV collections much smaller while proving every verified file can restore byte-for-byte.

### Highlights

- Creates verified pure-lossless WavPack `.wv` archives from WAV folders.
- Observed archive sizes commonly land around **30-50% of original WAV size** on suitable collections.
- Verifies each `.wv` by restoring it and comparing whole-file SHA-256 evidence.
- Builds and verifies final `.tar.gz` packages after archive creation.
- Shows per-file original bytes, archive bytes, and compression ratio.
- Uses bounded multi-file archival to take better advantage of multi-core systems.
- Loads restore packages and shows each file's original location.
- Restores WAV files and verifies restored bytes against the manifest.
- Provides optional, warning-gated source cleanup after `.wv` and `.tar.gz` verification succeeds.
- Shows detailed overall and current-item progress during long jobs.
- Ships as a self-contained Windows MSI with bundled `wavpack.exe` and `wvunpack.exe`.

### Safety Notes

WavCrusher does not treat "encoded" as success. A file is marked Verified only after a full restore comparison proves the original WAV bytes can come back exactly.

Optional source deletion is off by default. When enabled, WavCrusher rechecks verification evidence and deletes only after the package has been validated.

### Included Artifact

- `WavCrusher.Setup.1.0.21a.msi`

The installer targets:

```text
C:\Program Files\WavCrusher\
```

### Known Boundaries

- This is an alpha release, not a stable/production guarantee.
- Compression ratios are content-dependent; the 30-50% range is an observed result for suitable WAV collections, not a universal promise.
- WavCrusher is an archive creation, verification, and restore tool. It is not a complete backup strategy by itself.
