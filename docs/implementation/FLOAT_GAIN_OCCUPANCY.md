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

Neither result justifies changing the player format. The rank-bin measurement is a window result, not a full-file ratio or a realtime playback test. The next check is whether valid preimages expose an earlier integer grid or a second rounded operation. Require whole-WAV restoration and realtime playback before adopting a custom format.
