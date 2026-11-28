# Archive Safety Specification

WavCrusher's safety model is simple: a WAV archive is useful only when it can be restored exactly and the user can understand what happened.

## Core promise

An item marked **Verified** has passed the complete archival chain:

1. The original WAV was hashed with SHA-256.
2. WavPack encoded a pure-lossless `.wv` archive.
3. WavPack's verification pass succeeded.
4. WavCrusher restored the archive to temporary storage.
5. Restored length and full-file SHA-256 matched the original.
6. The final `.wv` was published and recorded with evidence.

WavPack audio MD5 is useful evidence, but it does not replace complete-file SHA-256 over the WAV wrapper and all bytes.

## Source handling

Source WAV files are archival inputs and are kept by default. Folder backups must prove each `.wv` and the final `.tar.gz` before reporting success. Their opt-in cleanup also requires rechecking the source hash. Standalone replacement follows the separate library rules below. Keep independent verified backups and perform recovery drills before either permanent removal action.

## Path safety

Scan-based package creation rejects overlapping source and destination roots. WavCrusher rejects unsafe relative paths, traversal, reserved metadata collisions, and directory reparse-point recursion. Manifest paths are treated as untrusted and revalidated before restore.

## Output safety

Archives are written to operation-owned temporary names first. A final `.wv` file is published only after verification succeeds. Existing outputs are conflicts, not overwrite targets.

## Package verification

After the final `.tar.gz` is created, WavCrusher must decompress and extract it into a verification workspace, then compare packaged payload hashes against the staged `.wv` and manifest content. Package completion must not be reported if extracted bytes differ.

## Standalone player files

Library compression uses the same per-file verification chain but does not produce a backup package. Copy-only compression keeps the WAV. **Compress & replace WAV** requires separate, explicit confirmation and writes the `.wv` beside the WAV without overwriting existing files. It saves verification evidence to the catalog before removal, locks and rechecks the published archive's length and SHA-256, then locks the WAV, verifies its original length and SHA-256, and removes it through that same [Windows file handle](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-setfileinformationbyhandle). A conflict, failed check, cancellation before removal, or inability to lock the WAV keeps the source. The published `.wv`, if verified, remains usable even when removal fails.

Playback is read-only and never counts as full-file verification. Auto-add and removal from the library change only catalog metadata. Standalone restore must not overwrite an existing file, and must compare the restored byte length and SHA-256 when original evidence is available.

Standalone library jobs write explicitly named outputs rather than scanning overlapping roots. They can write beside the input or to another folder on the same drive. An output must not be the input or replace an existing file or directory, and the chosen output folder must not be reached through a directory link or junction.

## Failure language

Failed, skipped, conflict, cancelled, and verified states must remain distinct in the UI, reports, manifests, and documentation. A completed operation with any issue must say so plainly.

## Performance boundary

WavCrusher may use bounded multi-core archival by processing multiple files at once, but concurrency must never weaken per-file verification, cancellation, or evidence recording.
