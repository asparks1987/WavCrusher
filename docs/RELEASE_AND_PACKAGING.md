# Release and Packaging Plan

## 1. Goals

A WavCrusher release must be:

- Usable offline on a clean supported Windows x64 machine.
- Independently recoverable with visible standard WavPack tools.
- Traceable to source, SDK, and dependency versions.
- Verifiable with release checksums.
- Complete with the project MIT license, upstream notices, and local documentation.
- Available at no cost from [GitHub Releases](https://github.com/asparks1987/WavCrusher/releases), with attribution to Aryn Mikel Sparks as the original developer.
- Conservative about auto-update and installation side effects.

## 2. Release form

The build script produces a **self-contained Windows x64 MSI installer** plus a published application folder under `artifacts/`. Setup includes a themed icon, desktop shortcut, and Start menu actions for launch, maintenance, and uninstall. WavPack sidecars and their license ship with the app. Check the [release notes](RELEASE_NOTES.md) for the features in a particular installer.

For an installer-only build command, run `.\build_installer.ps1`. It uses the shared WiX builder and prompts for a version unless you pass `-ProductVersion`. The MSI shows the MIT user agreement and lets the user change the default `C:\Program Files\WavCrusher` install directory. The per-user auto-add folder is created by the app, not owned by the MSI.

### GitHub Actions release builds

Version numbers identify releases, not commits. Routine fixes, features, documentation updates, and manual build-only runs do not bump the release version. Choose a new version only when preparing a release for publication, then tag the commit selected for that release. The tag supplies the installer version for the draft build.

Open **Actions > Build WavCrusher release > Run workflow** and enter a version such as `1.0.22a` to build an MSI from the selected ref. The run uploads the MSI as an artifact without creating a tag or release.

To prepare a release, push a new `v`-prefixed tag from the commit to release, such as `v1.0.22a`. The workflow builds that tagged source and, only if the build succeeds, attaches the MSI and generated notes to a draft on **Releases**. GitHub adds the tagged source archives when the release is published. Review the notes and test the MSI before publishing the draft. Use a new tag for each release rather than overwriting an existing release.

After installing, open **WavCrusher Setup** from Start or reopen the same MSI to choose **Reinstall**, **Repair**, or **Remove**. Reinstall forces all installed files to be copied again; repair uses the standard Windows Installer repair checks. Either can prompt for the original MSI if files are needed. To uninstall without finding the original download, choose **Uninstall WavCrusher** from Start or uninstall **WavCrusher** under **Settings > Apps > Installed apps**. Portable builds do not register with Windows Installer.

Normal uninstall preserves user data. To clear it, choose **WavCrusher Setup > Remove**, select **Remove WavCrusher user data (keep all audio)**, confirm with **Remove**, and click **Finish** after uninstall completes. This permanently deletes the current Windows account's catalog, including saved playlists and verification history. It does not remove the auto-add folder, audio or archives, other Windows accounts' data, or unrecognized files.

Current installed layout:

```text
C:\Program Files\WavCrusher\
  WavCrusher.WinForms.exe
  WavCrusher.*.dll
  LICENSE
  THIRD_PARTY_NOTICES.md
  wavpack.exe
  wvunpack.exe
  third_party/wavpack/
    LICENSE
    VERSION
    dependency.json
    win-x64/
      wavpack.exe
      wvunpack.exe
```

The MSI is generated at:

```text
artifacts/installer/WavCrusher.Setup.<version>.msi
```

A portable ZIP can still be added later as a secondary artifact because it is convenient to preserve beside archive sets.

## 3. Build command

```powershell
.\buildwavcrusher.ps1
```

To supply a release label without a prompt:

```powershell
.\buildwavcrusher.ps1 -ProductVersion <version>
```

The script publishes `win-x64` self-contained, prompts for a version when one is not provided, generates the themed application icon, copies WavPack sidecars, bootstraps WiX Toolset locally under `artifacts/tools/`, and builds the MSI.

The installer license page uses the repository's `LICENSE`; the installed and portable application folders keep that file and the third-party notices. Use `-NoRestore` only after restoring the matching Windows x64 publish dependencies.

Do not enable trimming unless the complete WinForms application and serialization paths are tested. Do not enable Native AOT merely for packaging simplicity.

## 4. Versioning

Use semantic versioning for application releases:

```text
MAJOR.MINOR.PATCH[-prerelease]
```

Archive profile and manifest versions are separate identifiers. App version changes do not automatically require a manifest major bump.

The MSI uses Windows Installer's numeric three-part product version only for package metadata. WavCrusher release labels are user-defined, so the installer is configured to replace an existing WavCrusher install regardless of MSI's numeric newer/older comparison.

## 5. WavPack dependency acquisition

For the pinned official release:

1. Retrieve the exact Windows x64 asset from the official project release.
2. Calculate SHA-256 locally.
3. Record version, source, asset filename, size, hashes, reported versions, and license files.
4. Store the complete upstream license unmodified.
5. Require build/startup verification against `dependency.json`.

Never put sample or guessed hashes into a release.

## 6. Build provenance

Release CI should record:

- Git commit/tag and clean-tree status.
- Runner OS/image.
- `dotnet --info`.
- NuGet lock-file hashes.
- WavPack dependency metadata/hash verification.
- Build commands.
- Test/corpus results.
- Artifact SHA-256.
- SBOM.

## 7. Signing

Code signing is recommended after project ownership, publisher identity, and certificate protection are established. Signing must not replace checksums or provenance.

Never commit signing secrets. Release workflows should use protected environments and least privilege.

## 8. Update policy

Version 1 should not contain an auto-updater or executable downloader. The About page may provide a plain source/release reference only when the user explicitly opens it.

## 9. Installer policy

The MSI installer is now part of the alpha release tooling. It must continue to satisfy:

- Per-machine install defaults to `C:\Program Files\WavCrusher`, with a directory selector.
- Desktop shortcut creation.
- Standard-user app operation after install.
- Uninstall that never touches archive/source/user content.
- Visible bundled WavPack tools and license/provenance metadata.
- No file associations unless explicitly designed later.
- Code signing when publisher identity and certificate custody are ready.

The installer must keep uninstall behavior scoped to installed application files and must not treat archive sets, manifests, reports, or user-created audio as installer-owned content.

## 10. Website and release copy

The dependency-free site under `/docs` can be deployed from the repository. It must:

- Match actual release status.
- Use no trackers, external fonts, or CDNs.
- Sell the observed 30-50% archive-size results for suitable WAV collections while avoiding guaranteed compression promises.
- Link to the source repository, GitHub Releases, and the browser user guide.
- Keep "Verified means byte-for-byte restored" precise and prominent.
- Keep current and historical notes distinct. Before publishing an MSI, run the [player release gates](PLAYER.md#before-releasing-a-player-build), including clean-machine install and maintenance. A successful Actions build does not exercise the installer wizard.

## 11. Archiving the project itself

For long-term recoverability, each stable release should preserve source, build documentation, SDK/runtime version information, NuGet lock metadata, exact WavPack binary/source release and license, manifest schemas/examples, test corpus generators, release evidence, binaries, and checksums.
