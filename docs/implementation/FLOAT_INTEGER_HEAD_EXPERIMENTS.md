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
