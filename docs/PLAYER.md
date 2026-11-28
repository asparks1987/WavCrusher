# WavCrusher player guide

This guide documents the current source build. The v1.0.21a installer predates the player; check the notes of the release you choose or follow the [build instructions](USER_GUIDE.md#1-start-the-player).

## Listen to the files you keep

1. Open **Library** and select **Add files** or **Add folder**, or drop audio files onto the list. The library references existing files without copying them.

To auto-add tracks, use **Open auto-add folder** and place WAVs in `%LOCALAPPDATA%\WavCrusher\AutomaticallyAddToWavCrusher` or its subfolders. The app scans on startup and every few seconds while idle, and retries files it cannot yet open. Removing a track from the library keeps the file and stops it from being re-added automatically; **Add files** overrides that choice.

The **Availability** column updates for all library tracks, not just auto-added WAVs. A file removed outside the app or on a disconnected drive shows as **Missing**; the catalog entry stays saved and becomes **Available** when the file is back at the same path. To clear stale entries, select them and choose **Remove from library**.

Click a Library column header to sort by it. Click the same header again to reverse the order. **Title** starts in alphabetical order, and **Availability** puts missing files first when you switch to it. The library keeps your sort while updating track availability.

Use Ctrl or Shift to select multiple tracks, then right-click a selected row (or press Shift+F10). The menu offers playback, queueing, verified compression, restore, and catalog-only removal. Actions apply to eligible tracks in the selection. Replacing a WAV still requires separate confirmation.
2. Find a track by title, artist, album, or filename. WavPack APEv2 text tags are read when present; files without tags use their filenames.
3. Double-click a track to play it and queue the visible library, or select specific tracks and click **Queue selected**.
4. Open **Now Playing** to see the silver transport deck, current track, and live audio spectrogram. Reorder the queue, turn on shuffle or repeat, and save or load a named playlist. The playback bar stays visible while you switch tabs.

### Transport and playlists

- Use the playback-position slider to seek. The smaller slider controls volume, and **Mute** silences the app without stopping playback or the signal view.
- The right-hand queue highlights the current track and shows a duration after that track is opened. Move entries up or down or remove them from the queue without deleting their audio.
- To save the current order, enter a playlist name and click **Save queue**. Choose a saved playlist and click **Load playlist** to bring it back. A playlist references file paths; if you move a file, import it again and update the playlist.
- The spectrogram shows the audio being decoded. Neither the visualization nor a successful listen verifies an archive.

The player targets mono/stereo PCM in WAV and pure-lossless WavPack, through 32-bit integer or IEEE float at 48 kHz. Hybrid WavPack, DSD, multichannel, and higher sample rates are outside this playback scope. Existing archive capabilities are not limited by the player. WavPack streams in bounded blocks through the bundled decoder, without a temporary WAV on disk. The displayed Windows shared-mix format is not a bit-perfect hardware-output claim.

The main player always applies a subtle playback voicing: a gentle high-frequency lift based on the [Audio EQ Cookbook](https://www.w3.org/TR/audio-eq-cookbook/), a small stereo-width lift mostly above the bass, and shared gain to leave room for peaks. Mono receives the tonal lift without widening. The player does not expose a switch for this effect. It only changes samples sent to the speakers; source files, compression, verification, restores, and the separate experimental float preview are unchanged.

## Compress and restore

- **Compress a copy** saves a verified `.wv` in a folder you choose and keeps the WAV. It uses the same byte-for-byte round-trip check as package creation. The library remembers the original size, compressed size, and verification hashes.
- **Compress & replace WAV** saves the verified `.wv` beside the WAV. After confirmation, WavCrusher saves the evidence, rechecks both files, then permanently removes the WAV and updates library, queue, and saved playlist paths. A failed check or locked file keeps the WAV. This is not a backup package; keep a separate copy before using it.
- **Restore original WAV** can write beside the `.wv` or to another folder. If the original WAV is still there, choose another folder: the player never overwrites an existing file. It checks the recorded archive hash and restored WAV length and SHA-256 when they are available. An imported `.wv` without original evidence can be decoded, but the app cannot independently prove that its wrapper is identical to a WAV it has never seen.
- **Archive & Restore** retains the existing backup package, package verification, source cleanup, and recovery workflows. Playback is not proof of archival integrity. Removing a track from the library removes its catalog entry, not the media file.

The catalog and playlists are stored locally in `%LOCALAPPDATA%\WavCrusher\library-v1.json`. Keep it if you want to preserve standalone verification evidence. No account is required.

## Before releasing a player build

1. Play 30 minutes each of stereo 32-bit integer and 32-bit float at 48 kHz on a documented Windows x64 reference machine. Seek near the beginning and end, pause/resume, check the visible underrun count stays at zero, and confirm playback writes no temporary WAV.
2. Repeat while a multi-file package job runs. If playback underruns, lower archive concurrency and rerun the check.
3. Test both matching and lower-resolution output devices. Shared mode should continue to play and report the Windows mix without claiming native output precision.
4. Restore a newly compressed standalone track and a pre-existing package. Compare originals byte for byte. Check that damaged or truncated inputs and existing destinations fail without overwriting files.
5. Build and install the self-contained MSI on a clean Windows x64 machine and play a `.wv` without installing another codec. Confirm the WavPack sidecars and license ship with the build.
