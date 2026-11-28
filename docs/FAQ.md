# WavCrusher FAQ

## Is WavCrusher free?

Yes. Official releases are distributed free through [GitHub Releases](https://github.com/asparks1987/WavCrusher/releases). The [MIT License](../LICENSE) permits use, modification, and redistribution, including commercial use. Keep the copyright and permission notices in copies or substantial portions of WavCrusher. A public thank-you to **Aryn Mikel Sparks**, the original developer, is appreciated but is not an additional condition. Bundled WavPack binaries retain their separate upstream license.

## Which release has the player?

The v1.0.21a alpha predates the player. This documentation describes the current source build. Check the notes of the release you choose or build the current source using the [user guide](USER_GUIDE.md).

## Can I play a compressed file without restoring it?

Yes. Now Playing streams supported `.wv` and WAV tracks without writing a temporary WAV. It supports mono and stereo PCM, including 32-bit integer and IEEE float audio at 48 kHz. Hybrid WavPack, DSD, multichannel, and higher rates are outside the tested playback scope. Playback support is separate from what the archival codec can compress.

## Does the output format always match the source?

No. WavCrusher shows the source format and Windows shared-mix format separately. Windows or the audio endpoint can use a different output format.

## Can I save on the same drive or in the same folder?

Yes for standalone **Compress to library** and **Restore original WAV** jobs, provided the destination isn't an existing file and the folder isn't reached through a directory link or junction. The source stays untouched. Recursive package jobs can also use the same drive, but require distinct directory trees that don't overlap.

## Will WavCrusher delete my original audio?

Not by default. Removing a library entry or running a standalone job does not delete audio. The separate package-only checkbox can remove a verified source after the final package passes validation and the source hash is rechecked. It is explicit and permanent. Keep redundant copies and run a recovery drill before using it.

## Does lossless mean that the entire WAV comes back?

For an item verified by WavCrusher, yes. The app restores the candidate and compares the whole-file length and SHA-256, covering the wrapper and metadata as well as the samples. If you import a pre-existing `.wv` without original evidence, decoding is possible but the app cannot independently compare it to an original it has never seen.

## How much space will I save?

Earlier runs on suitable WAV collections produced archives around **30-50% of the original WAV size**. It varies with source content. The player and archive workflow show measured sizes rather than promising a ratio. Standalone jobs keep the source, so making a compressed copy alone does not free space until you make a separate retention decision.

## Where are my playlists?

The library catalog, saved playlists, and standalone verification evidence are stored in `%LOCALAPPDATA%\WavCrusher\library-v1.json`. The catalog points to local media paths; back up the media separately and keep that JSON if you need the metadata.

## Can I recover without the app?

Yes. The compressed audio uses standard WavPack. Use `wvunpack` without options that change the header, use raw output, or normalize the audio. See the [recovery instructions](USER_GUIDE.md#6-recover-with-upstream-wavpack).

## Does the app upload anything?

No. The app runs locally without an account, telemetry, or audio uploads. The website has no project-provided analytics, ads, or external scripts. Following a link to GitHub takes you to GitHub.

## Is a package a complete backup strategy?

No single file or drive is a complete backup. Keep independent verified copies, store at least one elsewhere, and periodically test restoration. Keep the package manifest and a copy of the recovery instructions.
