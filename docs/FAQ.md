# WavCrusher FAQ

## Is WavCrusher free?

Yes. Official releases are distributed free through [GitHub Releases](https://github.com/asparks1987/WavCrusher/releases). The [MIT License](../LICENSE) permits use, modification, and redistribution, including commercial use. Keep the copyright and permission notices in copies or substantial portions of WavCrusher. A public thank-you to **Aryn Mikel Sparks**, the original developer, is appreciated but is not an additional condition. Bundled WavPack binaries retain their separate upstream license.

## Which release has the player?

This documentation describes the current source build. Check the notes for the installer you choose, or follow the [user guide](USER_GUIDE.md) to build from source when an installer is not yet public.

## Can I play a compressed file without restoring it?

Yes. Now Playing streams supported `.wv` and WAV tracks without writing a temporary WAV. It supports mono and stereo PCM, including 32-bit integer and IEEE float audio at 48 kHz. Hybrid WavPack, DSD, multichannel, and higher rates are outside the tested playback scope. Playback support is separate from what the archival codec can compress.

## Does the output format always match the source?

No. WavCrusher shows the source format and Windows shared-mix format separately. Windows or the audio endpoint can use a different output format.

## Can I save on the same drive or in the same folder?

Yes. **Compress a copy** and **Restore original WAV** keep their inputs and can write to an existing folder on the same drive. **Compress & replace WAV** always writes beside the WAV. None of these jobs overwrite existing outputs or use destination folders reached through links or junctions. Recursive packages require distinct directory trees that don't overlap.

## Will WavCrusher delete my original audio?

Not by default. **Compress & replace WAV** asks for confirmation, then permanently removes the WAV only after verifying the new `.wv` and rechecking both files. The separate package checkbox requires final package validation as well. Simply importing or removing a library entry never deletes audio. Keep redundant copies and run a recovery drill before either removal workflow.

## Does lossless mean that the entire WAV comes back?

For an item verified by WavCrusher, yes. The app restores the candidate and compares the whole-file length and SHA-256, covering the wrapper and metadata as well as the samples. If you import a pre-existing `.wv` without original evidence, decoding is possible but the app cannot independently compare it to an original it has never seen.

## How much space will I save?

Earlier runs on suitable WAV collections produced archives around **30-50% of the original WAV size**. It varies with source content. The player and archive workflow show measured sizes rather than promising a ratio. A compressed copy alone does not free space; use the separate verified replacement action when you intend to keep just the `.wv` locally.

## Where are my playlists?

The library catalog, saved playlists, and standalone verification evidence are stored in `%LOCALAPPDATA%\WavCrusher\library-v1.json`. The catalog points to local media paths; back up the media separately and keep that JSON if you need the metadata.

The library scans `%LOCALAPPDATA%\WavCrusher\AutomaticallyAddToWavCrusher` at startup and every few seconds while idle. **Open auto-add folder** takes you there. WAVs are indexed in place, including in subfolders. If you remove an auto-added track, use **Add files** to add it back.

## What happens if I move a file or disconnect a drive?

The catalog entry stays and its **Availability** changes to **Missing**. It becomes available if the file returns to the same path. Re-import a file moved elsewhere. Use the right-click menu to remove stale entries without touching audio, and click a column header to sort.

## Can I uninstall without losing my music?

Yes. Open **Installed apps** in Windows or **Uninstall WavCrusher** in Start. For repair, reinstall, or removal with optional catalog cleanup, open **WavCrusher Setup**. Cleanup only affects the current account's app data, not its audio, archives, or auto-add folder.

## Can I recover without the app?

Yes. The compressed audio uses standard WavPack. Use `wvunpack` without options that change the header, use raw output, or normalize the audio. See the [recovery instructions](USER_GUIDE.md#6-recover-with-upstream-wavpack).

## Does the app upload anything?

No. The app runs locally without an account, telemetry, or audio uploads. The website has no project-provided analytics, ads, or external scripts. Following a link to GitHub takes you to GitHub.

## Is a package a complete backup strategy?

No single file or drive is a complete backup. Keep independent verified copies, store at least one elsewhere, and periodically test restoration. Keep the package manifest and a copy of the recovery instructions.
