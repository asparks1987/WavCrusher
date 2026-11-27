# Float WAV Research: Rounded Gain

## Finding

Applying a single binary32 gain can make some output sample words unreachable. An exhaustive search of 7,864,321 normalized float gains between 1.03125 and 1.96875 found an exact held-out candidate for 12 of 14 stereo float demo tracks. The search used 640 distinct high-significand words from alternating windows; a separate set of windows checked the candidates. A synthetic gain control recovered its known multiplier. A control with unrestricted float significands produced no candidate.

Checking the 12 candidates across their whole WAV files found just 3 exceptions among 260,491,436 sample words. This identifies a property of the sample values, not the mastering tool or the exact operations used to create them.

## Coding Results

Two ways of using the gain were measured against the same source audio:

| Method | Evidence | Result |
| --- | --- | --- |
| Divide by the gain before WavPack, then multiply on decode | 12 complete WAV files; exact SHA-256, including container metadata and literal exceptions | Picking the smaller of direct and gain-aware encoding saved 12,480 bytes over direct fast WavPack. The gain-aware form by itself was larger overall. |
| Exclude unreachable words from each exact remainder rank bin | 336 stereo windows; unchanged integer heads; all selected rank packets reconstructed exactly | At width 18, estimated complete size fell from 7,987,951 to 7,953,681 bytes after charging four gain bytes per track. Savings rose from 27.449% to 27.760% of the 11,010,048 sample bytes. |

## Implementation Notes

For normalized gain significand `g` and unit `M = 2^23`, output significands below `g` are reachable from the preceding input exponent. At or above `g`, each reachable output comes from rounding the strictly increasing product `x * g / M`. Count the reachable words below each rank-bin endpoint using integer arithmetic and round-to-nearest, ties-to-even. The decoder maps a dense rank back to its original word. If any word cannot be represented, use the baseline packet for that block.

## Preimage Audit

The 12 source WAVs were rechecked against their baseline SHA-256 hashes. With each track's known final gain, the test chose a power-of-two step from the peak of each independently scaled stereo block and tried to regenerate every word from a signed 24-bit integer. It recovered 47,047,762 of 260,491,436 sample words (18.06%), but only 3 of 31,806 complete blocks. A separate conservative phase-intersection test did not leave any additional blocks with a possible constant offset at that step and with one final rounding. Controls verified the zero-offset and shifted-grid cases.

A second-gain search used 768 distinct intermediate significands with unique preimages for each track. Synthetic controls recovered a known second gain and rejected unrestricted preimages. Seven demo tracks had candidates consistent with held-out samples; after scanning all 149,466,624 words on those tracks, the most restrictive full-fit candidate for each still produced the same reachable significand set as the single-gain model. The actual compound rank trial chose none of its 168 candidate packets and saved zero bytes before metadata.

## Conditional Grid and Grouped Rank Coding

Grid membership was tested on 2,359,283 informative float words, using alternating windows for fitting and scoring. The baseline probability for each word was the exact number of grid values divided by the number of reachable values in its gain-aware bin. The tracks had 424,055 grid hits against 410,823.3 expected. The best held-out model gained 621.4 bits before metadata and lost bytes after the estimated overhead. The uniform control gained nothing and the injected twofold-odds control gained more than 124,000 bits. The measured grid bias does not justify a separate stream.

Packing exact non-power-of-two ranks together in groups of 64 reduced per-symbol bit rounding. On 336 matched windows the encoder selected grouped packets in 233 blocks. All 624 candidate packets decoded exactly, including the variants not selected; separate controls preserved signed zero, subnormals, NaN payloads, infinities, and maximum finite values. Rank size fell from 2,793,199 to 2,786,490 bytes. With unchanged integer heads, framing, and gain metadata, estimated complete size fell from 7,953,681 to 7,946,972 bytes (27.8207% saved).

Neither result justifies changing the player format. The rank-bin measurements are window results, not full-file ratios or realtime playback tests. A larger improvement needs a better model for the main integer signal, not just tighter packing of the remainders. Require whole-WAV restoration and realtime playback before adopting a custom format.
