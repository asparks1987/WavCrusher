# WavCrusher User Guide

This guide describes the current source build for Windows 10/11 x64. Check [GitHub Releases](https://github.com/asparks1987/WavCrusher/releases) for public installers and their release notes. If an installer is not listed, use the source build below. The [browser guide](guide.html) covers the same everyday workflows.

## 1. Start the player

Open the self-contained app from its MSI or published app folder. If you want the current source build, use the .NET 10 SDK:

```powershell
dotnet build WavCrusher.sln
dotnet run --project src/WavCrusher.WinForms --no-build
```

To build the MSI, run `.\build_installer.ps1` and enter a version when prompted. The self-contained installer includes the pinned WavPack tools, displays the MIT agreement, and lets you choose the installation directory. The default is `C:\Program Files\WavCrusher`.

Use **WavCrusher Setup** from Start to reinstall, repair, or remove the app. You can also uninstall it from **Settings > Apps > Installed apps**. Uninstall keeps data by default. To remove the current account's catalog, playlists, and library verification evidence, choose **Remove** in WavCrusher Setup, select **Remove WavCrusher user data (keep all audio)**, and click **Finish** after uninstall completes. Audio, archives, and the auto-add folder remain untouched.

Use **Open tracks...** in **Now Playing**, or select **Library** to add files or a folder. Dragging files or folders onto the library list works too. Library entries point to the media at its existing location. Adding or removing an entry doesn't copy or delete the media.

Choose **Open auto-add folder** to open `%LOCALAPPDATA%\WavCrusher\AutomaticallyAddToWavCrusher`. WAVs in this folder and its subfolders appear automatically at startup or within a few seconds after adding them. They stay where you put them. If you remove one from the library, you can use **Add files** to add it again.

Double-click a library track to play it, or select tracks and choose **Queue selected**. In **Now Playing**, use the live spectrogram, seek slider, volume and mute, and playlist controls. The [player guide](PLAYER.md) explains search, playlists, supported formats, and the local catalog.

Click a library header to sort and click it again to reverse the order. **Availability** marks a track missing without deleting it, and updates if the file comes back. Right-click a selection (or press Shift+F10) to play, queue, compress, restore, or remove selected items from the catalog.

## 2. Compress or restore one or more selected tracks

### Compress a copy or replace a WAV

1. In **Library**, select the WAV files you want to convert.
2. Choose **Compress a copy...** and select an existing folder to keep the WAV. Or choose **Compress & replace WAV...** and confirm permanent removal; this saves the `.wv` next to the original. Don't use a folder reached through a directory link or junction.
3. Wait for verification. The `.wv` is added to your library with its sizes and file hashes. In replacement mode, the WAV is removed only after the full round-trip test, saving verification evidence, and a final hash check of both files. If removal fails, the WAV is kept and the app reports the issue.

Neither action makes a `.tar.gz` or uses the package source-removal option. Keep a separate backup before replacing originals. Existing `.wv` files aren't overwritten. For a conflicting name, use **Compress a copy** and choose a different destination.

### Restore original WAV

1. Select the WavPack files you want to recover.
2. Choose **Restore original WAV...** and pick a folder without an existing WAV of that name. Restoring beside a `.wv` works if the old WAV isn't still there.
3. If the library has evidence for that item, WavCrusher compares the source archive hash and the restored WAV length and SHA-256. An imported archive without that evidence can still be decoded, but matching the original cannot be independently confirmed by the library.

The WavPack input is kept. To make a recovery copy without the app, see section 6.

## 3. Create a verified backup package

**Archive & Restore** is for a whole folder rather than selected library files.

1. Set **Source folder** and choose whether to **Include subfolders**. Set **Output folder** to a separate tree. Neither folder may contain the other; both may be on the same drive.
2. Click **Scan** to list WAVs. Close other apps that are recording to or editing those files before starting.
3. Click **Create package**. WavCrusher verifies each candidate `.wv` by restoring it to scratch space and matching the complete WAV length and SHA-256. The application then builds the `.tar.gz` and verifies the package by extracting it and comparing the payload.
4. Review overall and per-item progress and the final result. Keep the complete `.tar.gz` with its embedded manifest on independent storage. Do not treat skipped, failed, conflicting, or canceled items as verified.

Use enough free space for the compressed output, temporary restored WAV copies, package creation, and package verification. Smaller batches are safer when available space is limited. Earlier suitable collections retained roughly 30-50% of their original bytes as archives, but your results depend on the audio. The measured sizes are more useful than an estimate.

### Optional permanent source removal

**Remove source files after verified package creation** is off by default and warns before use. It applies only to verified items after both the `.wv` and final package have passed their checks and the original source hash is rechecked. It is separate from library replacement. Keep redundant verified copies and perform a recovery drill before enabling permanent cleanup.

## 4. Restore from a package

1. Open **Archive & Restore**, then open the `.tar.gz` from the package field. The app loads the embedded manifest and shows original locations, before-and-after sizes, ratios, and status. Use the **Clear** button beside a path to reset just that field.
2. Select **Restore to folder** or **Original locations**. A new restore folder is the safest choice for a test. Use original locations only if you intend to write to the recorded paths.
3. Click **Restore**. The application validates the paths and compares the recovered WAV with the length and SHA-256 in the manifest before publishing it.
4. Review restored and failed items. Existing WAVs are reported as conflicts and left alone.

## 5. Understand the result

- **Verified:** The complete restored WAV matched the original length and SHA-256 and the item passed the verification workflow.
- **Failed:** A required stage did not pass; read its message before retrying.
- **Conflict:** The target already exists or an output name is in use.
- **Skipped:** The item was not processed.
- **Cancelled:** The operation did not finish; do not assume the affected item is verified.

A track that sounds correct is not on its own proof that its header, metadata chunks, and all other bytes still match. Verify and test your backups even if playback works.

## 6. Recover with upstream WavPack

Each `.wv` is a standard archive. From the directory containing the decoder in PowerShell:

```powershell
.\wvunpack.exe --no-overwrite "E:\Archive\Album\Track.wv" -o "D:\Recovered\Album\Track.wav"
Get-FileHash "D:\Recovered\Album\Track.wav" -Algorithm SHA256
```

Use a new destination. Compare the restored hash with the original WAV hash retained in the manifest or your own records. Don't force a new WAV header, output raw samples, normalize floats, or add format-conversion options if you need the exact original file.

## 7. Common problems

| Problem | What to do |
|---|---|
| A package destination overlaps the source | Pick a sibling or completely separate folder tree, on the same or another drive. A Library job does not have that tree restriction. |
| A Library destination already exists | Choose another folder. If restoring beside the archive, check whether the original WAV is still there. |
| A WAV is unsupported | Keep the original. The format inside a `.wav` can be unsupported even when its filename is correct. |
| The source changed during a job | Stop recorders, editors, or sync activity touching the file and retry from a fresh scan. |
| A round-trip or package check failed | Keep the original and any known-good backups. Inspect the failure message and retry on known-good storage with trusted tools. |
| Playback format differs from output | The Windows shared mix and source format are shown separately. A recording's bit depth is not a claim about the device's hardware output. |
| A playlist entry no longer plays | Check whether the source file was moved or a drive was disconnected. Library entries reference paths; they don't embed the audio. |

For the exact safety contract see [Archive Safety Specification](ARCHIVE_SAFETY_SPEC.md). For questions about free use, modifications, and attribution see the [FAQ](FAQ.md) and [MIT license](../LICENSE).
