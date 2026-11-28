# Float Codec Research: Integer Heads

These trials used the same 336 stereo windows from the 14 float demo tracks, including 312 at 44.1 kHz and 24 at 48 kHz. The input was the 18-bit rounded integer head already used in the split codec. The exact float remainder was held fixed.

## Prediction and Adaptive Error Coding

The prototype fitted fixed-point predictors with 8, 16, or 32 taps and tried direct stereo and reversible mid/side. It compared a fixed Golomb modulus, one adapted to recent errors, and one that also used the current first-channel error to estimate the second channel's modulus. All three per-block winners restored their input integers exactly. Sizes include predictor coefficients and initial error state.

| Model | Integer head bytes |
| --- | ---: |
| Fixed error scale | 5,297,940 |
| Adaptive error scale | 5,283,511 |
| Stereo-conditioned scale | 5,286,806 |
| Smallest prototype option per block | 5,282,633 |
| Plain HALAC head reference | 5,158,724 |

Adaptation helped both the synthetic transient control and the demo material, but it did not beat the head reference at either rate.

## Reversible Rotation Before HALAC

Four rotations used stereo covariance measured with zero, one, two, or four differences. A three-step integer lifting transform applied the rotation exactly reversibly, charging four coefficient bytes per tile. Plain and fixed mid/side controls used the same native encoder settings. All 12 transformed or control streams verified by SHA-256 before and after undoing the transform.

| Selection | Integer head bytes |
| --- | ---: |
| Plain | 5,158,724 |
| Fixed mid/side | 5,153,864 |
| Best per sample rate with rotations available | 5,153,554 |

The rotation added 310 bytes of savings over fixed mid/side. Holding the grouped float remainders and prior framing constant gives an estimated complete size of 7,941,802 bytes from 11,010,048 PCM bytes, or 27.8677% saved. This is a window estimate, not a whole-file result, a realtime playback measurement, or evidence for changing the app format.

## Anchor and Correction Streams

An exact split kept every other integer sample as an anchor and stored the difference between each missing sample and its fixed-point interpolated value. The trial compared one to three levels and fixed linear, fixed Lanczos, and fitted filters. It charged every native stream, predictor coefficient, and estimated frame header. A synthetic fixture produced zero prediction errors with its known interpolator. All 18 demo head packages, including direct and reversed mid/side controls, reconstructed exactly.

| Best form | Integer head bytes |
| --- | ---: |
| Fixed mid/side | 5,153,864 |
| Best direct or reversed per rate | 5,153,744 |
| Best anchor split per rate (16-tap, one level) | 5,159,616 |
| Earlier mid/side or rotation per rate | 5,153,554 |

Grouping correction pairs within each block by anchor slope, curvature, or fourth difference was also exact. Each of the nine reorderings used a deterministic permutation recalculated from decoded anchors, so no ordering map was stored. All orderings made the correction stream larger at both sample rates. The best complete estimate is unchanged.

With the current remainders and framing fixed, reaching 30% savings on these windows requires another 234,769 bytes (about 0.68 bits per sample) from the head. Reaching 50% requires 2,436,778 bytes, or 47.3% of the tested head size. These are gaps to the targets for this split and corpus, not universal limits on a lossless codec.

## Coding the Anchor Corrections

Two follow-up experiments kept the corrections in time order. Both used the same 16-tap anchor split and charged the native streams, side data, and framing.

| Strategy | Selected head bytes across both rates |
| --- | ---: |
| Unmodified anchor split | 5,159,616 |
| Fixed or anchor-adaptive quotient and remainder available | 5,159,616 |
| Prediction from anchors and earlier corrections available | 5,158,627 |
| Best earlier head (mid/side or rotation) | 5,153,554 |

The quotient experiment tried fixed widths and widths derived from anchor curvature in 64- and 256-frame spans. It compared centered and floor splits. All 30 packages restored exactly; the closest nontrivial split was still 401 bytes larger in aggregate than keeping the corrections intact.

The prediction experiment fitted fixed-point filters to each tile and used decoded anchors and earlier correction samples as features. A synthetic fixture recovered the known dependence, and all 12 native demo packages reconstructed exactly. The 48 kHz windows saved 989 bytes over their natural anchor corrections. At 44.1 kHz, the eight-lag joint model reduced the native payload by more than 21 KB but needed 31,200 bytes of coefficients. A smaller or shared coefficient representation is worth testing before ruling out that predictor. The best complete estimate and production player format are unchanged.

## Compact and Shared Predictor Tables

The compact trial rounded predictor coefficients to between 5 and 14 fractional bits. For each candidate, the encoder recalculated and stored the exact prediction error. The best coefficient packet used signed variable-length values, layout and delta options, and optional Brotli. All 42 candidates restored exactly. Eight fractional bits at 44.1 kHz cut the best table to 13,896 bytes; nine at 48 kHz needed 1,214 bytes.

The shared trial clustered blocks by the error their candidate coefficients produced, then refitted each shared model. At 44.1 kHz, 16 models shared across the rate group used 955 bytes for coefficients and assignments. At 48 kHz, eight models used 427 bytes. All 14 shared-table candidates restored exactly after saving and reading their model and assignment data.

| Strategy | 44.1 kHz head bytes | 48 kHz head bytes | Combined head bytes |
| --- | ---: | ---: | ---: |
| Earlier mid/side or rotation | 4,835,878 | 317,676 | 5,153,554 |
| Best compact tile model | 4,834,250 | 317,331 | 5,151,581 |
| Best shared table | 4,832,016 | 316,827 | 5,148,843 |

With unchanged float remainders and framing, the estimated complete size is 7,937,091 bytes from 11,010,048 PCM bytes (27.9105% saved). The gain over the earlier head is 4,711 bytes. This was a window benchmark with shared models fitted to those windows. It does not establish a whole-WAV ratio or realtime playback, and it does not change the shipping codec.

## First Whole-WAV Shared Predictor Trial

The complete lab container stores the original WAV wrapper and trailing bytes, a shared predictor table with block assignments, two compressed integer streams, and the exact float ranks. Every byte is included in the size. Each original and reconstructed full WAV length and SHA-256 matched.

| Float source | Rate | Original bytes | Fast WavPack bytes | Lab bytes | Lab savings | Lab encoding time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Fragile Echoes | 44.1 kHz | 62,854,774 | 44,242,546 | 43,919,938 | 30.125% | 9.34 s |
| My only sunshine | 48 kHz | 93,991,832 | 63,089,894 | 62,238,620 | 33.783% | 13.22 s |

Across these two sources the lab files saved 32.317% of the complete WAV bytes and 1,173,882 bytes relative to the fast WavPack files. Whole-file verification took 2.73 and 3.88 seconds, respectively.

Muted Windows playback used two native decoder pipes and restored float ranks block by block without writing decoded WAVs. After sequential pre-roll to interior frames, all 176,400 and 192,000 submitted frames matched the original PCM, and both four-second windows had zero underruns. Preparation took 1.48 and 1.89 seconds. This is not direct random seeking, full-song device playback, or bit-exact physical mixer output.

These two sources were already near or above 30% with fast WavPack. The trial proves the combination works on whole recordings at both rates, not that it crosses 30% for most tracks. The lab encoder was slower, its reader is not a released file format, and WavCrusher still uses fast WavPack for the player.

## Automatic Gain and Parallel Whole-WAV Compression

The encoder now infers a gain from disjoint source windows and uses gain-independent ranks when none pass the held-out check. It does not take a known multiplier from the benchmark inputs. Four workers encode batches of at most 24 rank blocks, then write them in source order. The two independent native head streams can also encode concurrently.

| Float source | Rate | Inferred gain | Lab bytes | Savings | Encoding |
| --- | ---: | ---: | ---: | ---: | ---: |
| After the Noise | 44.1 kHz | 15,919,556 | 52,028,843 | 23.453% | 5.34 s |
| Medicate Me | 44.1 kHz | None | 64,200,160 | 27.426% | 4.65 s |
| Two Days | 44.1 kHz | None | 55,831,519 | 28.600% | 3.97 s |
| My only sunshine | 48 kHz | 9,342,215 | 62,238,620 | 33.783% | 6.20 s |

The four complete archives saved 28.702% overall and 1,570,908 bytes versus their fast WavPack files. The 48 kHz control's size was unchanged; its encoding time dropped from 13.22 to 6.20 seconds in these runs. The lab format is still slower than the fast WavPack benchmark.

All four reconstructed the complete source WAV SHA-256 and length, including both no-gain cases. Four seconds of interior PCM per track matched the source exactly and played muted without underruns through the Windows shared endpoint. Preparation still used sequential pre-roll, not direct random access. The harder tracks confirm that the format does not consistently reach 30%. Production code and archive safety are unchanged.

## Indexed Playback Groups

Because the native decoder CLI cannot seek to a frame, the indexed lab format divides both native lanes into independently decodable groups. It keeps the exact float ranks and predictor table and records the compressed lengths of each group. A seek jumps to the selected group and discards frames only within that group. The streaming decoder pre-opens the next pair of compressed streams before the current group ends.

| Source | Group tiles | Archive bytes | Added vs. unindexed | Seek and buffer fill |
| --- | ---: | ---: | ---: | ---: |
| Medicate Me (44.1 kHz) | 64 | 64,219,656 | 19,496 | 535 ms |
| Medicate Me (44.1 kHz) | 256 | 64,204,808 | 4,648 | 441 ms |
| My only sunshine (48 kHz) | 64 | 62,259,044 | 20,424 | 414 ms |
| My only sunshine (48 kHz) | 256 | 62,243,732 | 5,112 | 651 ms |

All four indexed archives reconstructed the whole source WAV SHA-256 and length. Each passed a non-aligned seek to the last 49 frames and four seconds of muted Windows playback starting at an interior position and crossing a group boundary. Every submitted PCM byte matched; no underruns occurred. Timings include device initialization and buffer fill, not just decoder work. No decoded WAV was written during playback. The repacking benchmark used temporary integer WAVs only during encoding.

The smaller groups bound how much decoding a seek can require; the larger groups use less storage overhead. These two tracks and single timing observations do not establish latency on other hardware. The indexed reader and format remain experimental and are not integrated into the player.

## Separate Codec Selection for Indexed Lanes

The two 256-tile indexed archives were rebuilt without changing their float ranks or predictor assignments. Each anchor and correction lane was tried with HALAC, the bundled WavPack encoder at `-h -x1` and `-hh -x3`, and MPEG-4 ALS. All 184 lane candidates reproduced their complete integer WAV hashes. The serialized mixed archive selected by measured size and paid two codec bytes per group.

| Source | Indexed HALAC | Best WavPack-only lanes* | ALS-only lanes* | Actual mixed archive |
| --- | ---: | ---: | ---: | ---: |
| Medicate Me | 64,204,808 | 64,159,213 | 64,075,142 | 64,055,934 |
| My only sunshine | 62,243,732 | 62,350,177 | 62,144,700 | 62,130,160 |

\* Complete totals calculated from the measured and verified lane payloads plus framing; only the mixed choice was serialized and fully streamed.

The two mixed archives saved 257,798 bytes versus indexed HALAC. Savings versus the original WAVs were 27.589% and 33.898%. ALS won 36 of 46 lanes, HALAC won seven, and WavPack won three. Both complete WAV hashes matched, including the final-frame seek checks. The interior Windows playback windows crossed group boundaries with exact PCM and no underruns. Seek and buffer fill took 773 and 931 ms, slower than the prior indexed runs.

The measurements trade some storage for more decoder paths. They do not establish that the mixed route is appropriate for distribution or that it meets the compression goal on the broader corpus. No production dependencies, format, or safety behavior changed.

## Bundled-Only Indexed Prototype

Three full source WAVs were encoded directly into 64-tile indexed groups. The prototype inferred the final gain when supported, fitted the shared predictor, and compressed both integer lanes with the existing bundled WavPack encoder at `-h -x1`. It did not run HALAC or ALS for encoding or playback. The exact rank stream, original wrapper, predictor data, and index are included in the archive size.

| Source | Direct fast WavPack | Indexed prototype | WAV savings | Encode / exact verify | Seek and fill |
| --- | ---: | ---: | ---: | ---: | ---: |
| Ghost (44.1 kHz) | 71,667,400 | 70,543,195 | 28.393% | 7.90 / 3.91 s | 608 ms |
| Medicate Me (44.1 kHz) | 64,397,572 | 64,208,143 | 27.417% | 4.80 / 1.56 s | 362 ms |
| My only sunshine (48 kHz) | 63,089,894 | 62,435,845 | 33.573% | 6.23 / 3.64 s | 569 ms |

The complete archives saved 29.819% overall and 1,967,683 bytes beyond direct fast WavPack on these three inputs. Every full WAV SHA-256 and length matched. Final-frame seeking and four seconds of muted Windows playback across an indexed group boundary returned exact source PCM with zero underruns on every track. Playback ran from compressed lanes and did not write decoded WAVs.

This removes the extra native codec dependencies from the prototype, but encoding plus verification was slower than direct fast WavPack in the earlier benchmark. It also does not establish 30% savings on most tracks. The shipping player and archival safety rules are unchanged.

## Reusing Predictor Models on Unseen WAVs

The 44.1 kHz trial reused 15 predictors learned from Ghost and Medicate Me plus one zero predictor. It scored each candidate on 48 sample positions per block and stored the selected table and assignments in the archive. The decoder did not need the training material. Black Ribbon Year and Two Days were not used to learn the reused table. Each was also encoded with a full refit, keeping the float rank and indexed WavPack stages otherwise unchanged.

| Source | Mode | Archive bytes | WAV savings | Encode time | Predictor time |
| --- | --- | ---: | ---: | ---: | ---: |
| Black Ribbon Year | Refit | 62,053,502 | 28.462% | 6.93 s | 1.43 s |
| Black Ribbon Year | Reuse | 62,207,307 | 28.284% | 4.73 s | 0.03 s |
| Two Days | Refit | 55,917,530 | 28.490% | 4.84 s | 1.27 s |
| Two Days | Reuse | 56,056,379 | 28.313% | 3.23 s | 0.02 s |

Reuse cut measured encoding time by about one-third, adding 292,654 bytes compared with refitting. Both reused archives were smaller than the direct fast WavPack baselines, by 943,422 bytes combined. All four complete WAV SHA-256 hashes, final-frame seeks, and four-second indexed boundary playback checks passed with exact PCM and zero underruns. Two Days exercised the no-gain fallback. These are single-run timings on two held-out tracks, not a speed guarantee. No production encoder or player behavior changed.

## Lightweight Adaptation of Borrowed Predictors

The follow-up used the same two held-out inputs and archive layout. It started with the borrowed predictor table, selected a model for each block, and updated the selected models using samples from the new track. The zero model stayed available. The light modes used either 48 sample positions per block for one pass or 128 positions for two passes; prediction errors and float ranks remained exact.

| Source | Mode | Archive bytes | WAV savings | Encode | Predictor |
| --- | --- | ---: | ---: | ---: | ---: |
| Black Ribbon Year | Light 48 | 62,113,552 | 28.393% | 7.60 s | 0.24 s |
| Black Ribbon Year | Light 128 | 62,086,896 | 28.423% | 5.16 s | 0.18 s |
| Two Days | Light 48 | 55,991,531 | 28.396% | 3.32 s | 0.06 s |
| Two Days | Light 128 | 55,962,082 | 28.433% | 3.43 s | 0.17 s |

Light 128 recovered 214,708 of the 292,654 bytes lost by unmodified reuse, about 73%. Its total encoding time was 8.59 seconds, about 27% less than the earlier 11.76-second full refit; the prior strict-reuse run was faster still. Treat these as separate single runs, not a throughput guarantee. All four full-WAV SHA-256 checks and final seeks matched; exact muted boundary playback had no underruns. The speed and savings are still short of the broader goal, and the production format is unchanged.

## Fixed-State Rank Packing

The new path uses a 64-bit rANS state with 24-bit probability mass. Each rounding bin supplies its own near-uniform alphabet, including optional gain restrictions. Special words and signed zero are encoded exactly. The encoder compares the state packet against the original plain rank packet, rather than building all three of the older grouped and gain-specific alternatives.

On 12 exact windows per input in the same run, Black Ribbon Year's rank preparation fell from 104.36 to 15.43 ms and Two Days' from 75.64 to 7.93 ms. The first selected the new packet in all 12 windows; the second kept the original plain packet in all 12. Separate controls covered mixed radices through the full probability mass, signed zeros, subnormals, infinities, NaN payloads, and maximum finite words.

| Source | Prior archive | Fixed-state archive | Prior encode | Fixed-state encode | New seek and fill |
| --- | ---: | ---: | ---: | ---: | ---: |
| Black Ribbon Year | 62,086,896 | 62,081,770 | 5.16 s | 3.44 s | 1,151 ms |
| Two Days | 55,962,082 | 55,962,084 | 3.43 s | 2.75 s | 355 ms |

Both full sources matched their WAV length and SHA-256, including final seeks and four-second indexed playback windows with exact PCM and no underruns. Whole-file timings compare separate single runs. This reduces encoding work rather than moving the compression ratio materially. Direct fast WavPack is still faster and the production codec remains unchanged.

## Whole-Corpus Average

The full benchmark ran one bundled-only indexed configuration on all 14 stereo 32-bit float demo WAVs, using lighter predictor tuning and fixed-state rank packing at both rates. Thirteen tracks were 44.1 kHz and one was 48 kHz. All complete container bytes were counted.

| Measure | Result |
| --- | ---: |
| Source WAVs | 1,208,625,530 bytes |
| Direct fast WavPack | 880,214,520 bytes; 27.172% saved |
| Indexed prototype | 871,459,312 bytes; 27.897% saved |
| Mean of 14 track savings | 27.943% |
| Median track savings | 27.901% |
| Individual savings range | 23.341% to 33.479% |
| Smaller than direct fast WavPack | 14 of 14 |

The target is to approach a 30-50% average lossless reduction, not to guarantee 30% on each track. The measured library size is 25,421,441 bytes above the 30% reduction mark. Two tracks reached 30% and none reached 50%; those counts describe the spread rather than a per-track acceptance rule.

All 14 WAV lengths and SHA-256 hashes matched. Each archive returned the correct final frames after a seek and played an exact four-second interior window across a group boundary with no underruns. Seek and initial fill took 171-1,012 ms. Total encode and exact verification were 41.60 and 25.94 seconds. The earlier fast WavPack benchmark took 24.16 seconds across its encode and verification stages. These runs are not a full-song device test or a production speed guarantee. This prototype is not integrated into the player, and archival safety is unchanged.

## Direct Native Pipes for Indexed Groups

WavPack now receives the integer head WAV bytes over stdin rather than from scratch WAV files in the lab. Its output files still pass native verification. For playback and full verification, the decoder receives only the selected, bounded compressed byte range on stdin and returns PCM on stdout. It no longer needs to extract a compressed group to a temporary file. The encoded encoder staging files and exact-rank staging file are still present during archive creation.

| Source | Archive bytes, unchanged | Pipe encode / exact verify | Pipe seek and fill |
| --- | ---: | ---: | ---: |
| Ghost (44.1 kHz) | 70,560,040 | 3.93 / 2.15 s | 584 ms |
| My only sunshine (48 kHz) | 62,524,533 | 3.18 / 1.79 s | 395 ms |

Both archives reconstructed the original WAV length and SHA-256, returned the exact final frames, and played across an indexed boundary with exact PCM and no underruns. The corresponding file-based runs took 3.60 / 2.07 and 3.17 / 2.03 seconds for encoding and verification. There is no consistent speed improvement in these single runs. The benefit is removing temporary integer WAVs during encoding and removing all temporary decoded or compressed files from playback. The ratio, shipping player, and retention rules are unchanged.

## Indexed Reader in the Application Library

The WavPack project now contains the WFB2 preview reader and tile decoder. They validate the group directory and original WAV wrapper, seek to an indexed group, and feed bounded ranges from the open archive directly to the bundled WavPack decoder. The reader outputs interleaved 32-bit float stereo frames and exposes the preserved WAV wrapper for a caller that verifies a complete restore. It supports the prototype's plain and fixed-state rank packets, not all older lab formats.

| Existing prototype archive | Full WAV verification | Seek and fill | Exact playback frames | Underruns |
| --- | ---: | ---: | ---: | ---: |
| Ghost (44.1 kHz) | 4.94 s | 329 ms | 176,400 | 0 |
| My only sunshine (48 kHz) | 3.17 s | 182 ms | 192,000 | 0 |

The focused harness compiled the WavPack project, then used its reader against both complete archives. Both original lengths and SHA-256 hashes, final-frame seeks, cancellation checks, and four-second boundary playback windows passed. The reader does not create an archive, add a file extension to the WinForms player, or change source retention. These are library-level results, not a GUI integration or a new compression measurement.

## Encoder Tile Core in the Application Library

The tracked encoder now derives the 18-bit integer heads, reversible mid/side anchors and corrections, and exact IEEE rank packets. The encoder and decoder share the interpolation and prediction arithmetic. The reader also accepts a raw 32-bit float tile when the rank packet would expand. This is an experimental addition to WFB2; earlier lab readers may not recognize raw tiles.

The focused harness rebuilt the library and encoded and decoded 336 matched windows on all 14 float demos using nonzero predictor coefficients. All PCM bytes matched. The encoder chose 288 gain-shaped fixed-state and 48 plain rank packets. Signed zero, subnormals, NaN payloads, infinities, maximum finite words, silence, and noise round-tripped. The noise fixtures did not choose raw storage, so the raw decoder was checked separately.

This is a tile-level result. The tracked encoder does not yet write a complete indexed file or expose a WinForms workflow. Archive formats, source retention and package verification remain unchanged.

## Verified Whole-File Writer in the Application Library

`IndexedFloatEncoder` now writes complete WFB2 previews for stereo IEEE float32 RIFF WAVs at 44.1 and 48 kHz. It learns its gain and predictor table from the input, processes one indexed group at a time, and uses only bundled WavPack tools. It stages the output, verifies a full streamed reconstruction against the original length and SHA-256, and moves it into place without overwriting any existing path. The original is never removed.

| Whole-WAV benchmark | Result |
| --- | ---: |
| Demo WAVs | 14 |
| Original bytes | 1,208,625,530 |
| Verified WFB2 bytes | 872,476,176 |
| Aggregate reduction | 27.8125% |
| Mean track reduction | 27.8608% |
| Smaller than direct fast WavPack | 13 of 14; 7,738,344 bytes smaller overall |
| Total encoding and verification | 106.83 s |

Every published archive hash and final-frame seek matched. Four-second indexed boundary playback matched the 44.1 and 48 kHz sources exactly with zero underruns. A destination conflict left the existing bytes unchanged, and a failed decoder verification did not publish an archive or change the source. The focused harness used the built library. The writer and reader are not yet exposed in WinForms; standard WavPack packages and source retention remain unchanged.

## WinForms opt-in preview

Launch the preview from the installed or published app with `WavCrusher.WinForms.exe --float-preview`. From the repository, use:

```powershell
dotnet run --project src/WavCrusher.WinForms -- --float-preview
```

Use **Compress WAV** to create a verified `.wfblab` from a supported stereo 32-bit float WAV at 44.1 or 48 kHz. Encoding verifies the recovered source bytes before publishing and leaves the original WAV in place. Use **Open archive** for an existing `.wfblab`, or pass its path after `--float-preview`. The preview streams the compressed audio through Windows shared-mode WASAPI without writing a temporary decoded WAV. Pause to seek with the position slider. The standard WavPack, package, and library workflows are unchanged.

The focused WinForms Release check opened an archive in the preview and enabled playback. The renderer submitted four seconds of exact float PCM across an indexed block boundary at both 44.1 and 48 kHz with no underruns on the test endpoint. First PCM was submitted in 617 ms and 387 ms respectively. This was a muted endpoint check, not a listening test or a full UI walkthrough.
