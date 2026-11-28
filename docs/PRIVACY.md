# Privacy

## Local use

WavCrusher plays, compresses, verifies, and restores audio on your Windows computer without a WavCrusher account or audio uploads. The app does not include advertising or telemetry. Downloading an installer or restoring source-build dependencies is separate from using the app.

## What the app reads

- WAV and WavPack files you open, add to the Library, or select for an archive job.
- Paths, names, basic file attributes, and supported WavPack tags for library and archive operations.
- The saved library paths for availability checks, and WAVs in the per-user auto-add folder and its subfolders. Auto-add indexes those files where they are; it does not move them.
- The selected package and manifest on restore, including any recorded original paths.

## What the app writes

- The library catalog, saved playlists, and standalone verification evidence in %LOCALAPPDATA%\WavCrusher\library-v1.json.
- WAV, WavPack, and backup package outputs at the requested paths, plus operation-owned scratch files and archival evidence as needed.

Sources stay untouched by default. Separately confirmed library replacement requires a byte-for-byte round trip, saved evidence, and final source and archive hash checks. The package cleanup option requires full item and package verification and a source hash recheck. Neither workflow authorizes deleting unrelated audio.

Normal uninstall preserves app data. The setup wizard offers optional cleanup of the current account's catalog and known app-generated files. It does not delete audio, backups, or the auto-add folder.

## Sharing information

Catalogs, manifests, reports, and screenshots can include paths that disclose personal or project names. Review and redact them before sharing. Use disposable media when reporting bugs; do not upload private recordings to demonstrate an issue. See the [support guide](../SUPPORT.md) and [security policy](../SECURITY.md).

This static website loads its own assets and uses no project analytics, remote fonts, CDNs, or third-party scripts. GitHub links take you to GitHub.

Adding telemetry, crash upload, cloud backup, or automatic updates would require a separate privacy review and clear documentation.
