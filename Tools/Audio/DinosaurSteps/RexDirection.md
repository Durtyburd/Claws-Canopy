# T. rex stereo direction check

## Recorded pair, 14 December 2026

**All six contacts favored the expected ear.** The isolated steps were strongly panned, with a measurable copy in the opposite channel. The full mix remained less one-sided because canopy continued in both channels. Actor 19 walked away from the same listener position (−109, 2.506, 94) in both recordings. The measured right axes were −Z for left and +Z for right. Corresponding distances differed by at most 0.058 m. Each eight-second recording has 384,000 stereo frames at 48 kHz.

Energy columns below show left/right sums of squares in millions of PCM16 counts squared for the first 150 ms. The two advantage columns are expected-channel energy divided by opposite-channel energy in dB. The last compares total fitted step energy with fitted stereo canopy energy in the same window.

| Run, take | Onset s | Distance m | Projection | Raw mix L/R | Fitted step L/R | Raw advantage | Step advantage | Step vs canopy |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Left 2 | 2.53867 | 8.082 | −0.9727 | 37489 / 5152 | 31863 / 23.17 | 8.62 | 31.38 | +4.05 |
| Left 1 | 3.92533 | 9.715 | −0.9812 | 36501 / 7145 | 27636 / 9.62 | 7.08 | 34.58 | +2.58 |
| Left 2 | 5.33333 | 11.353 | −0.9863 | 30605 / 7229 | 23062 / 4.30 | 6.27 | 37.29 | +1.80 |
| Right 2 | 2.60267 | 8.140 | +0.9731 | 6634 / 37530 | 22.40 / 31698 | 7.53 | 31.51 | +4.35 |
| Right 1 | 3.96800 | 9.770 | +0.9814 | 8296 / 34780 | 9.36 / 27489 | 6.23 | 34.68 | +2.71 |
| Right 2 | 5.35467 | 11.407 | +0.9864 | 8154 / 29532 | 4.20 / 22942 | 5.59 | 37.37 | +1.78 |

The listener and actor shared nearly the same X coordinate. As the animal receded, the vertical offset became a smaller fraction of the distance, putting the source closer to the lateral axis. The isolated step imbalance increased even while the raw imbalance fell. Raw energy includes interference between the canopy and step, so subtracting the two energy columns does not recover the canopy.

### Independent calculation

From the repository root with the saved runs available, use the following commands.

```powershell
python -B Tools/Audio/DinosaurSteps/verify_rex_direction.py Builds/CrewPreview/DinosaurMixLeft/20261214-075137-538-UTC Builds/CrewPreview/DinosaurMixRight/20261214-075152-183-UTC
python -B Tools/Audio/DinosaurSteps/verify_dino_mix.py Builds/CrewPreview/DinosaurMixLeft/20261214-075137-538-UTC
python -B Tools/Audio/DinosaurSteps/verify_dino_mix.py Builds/CrewPreview/DinosaurMixRight/20261214-075152-183-UTC
python -B Tools/Audio/DinosaurSteps/audit_rex_pair.py
```

The independent script uses the known canopy offsets (29,696 left and centered, 30,720 right in output frames) and logged contact frames, which matched the waveform onsets here. It estimates each canopy gain from the first still second, subtracts that fixed reference and projects the residual onto the source WAV without clamping negative gains. This checks the original joint fit rather than independently discovering the clip identities. Both 150 and 500 ms windows agreed with the primary direction ratios to within 0.01 dB. Full-clip opposite gains were positive at 0.00867–0.02037, with minimum channel correlation above 0.9997. No zero-channel bound was needed.

More than 99.9% of each fitted contact's stereo energy lay in one channel. Compared with the corresponding centered 061539-108 walk takes at similar distances, combined step energy changed by less than 0.02 dB. A simple arithmetic mono average reduced these lateral steps by 2.77–2.90 dB relative to the centered ones. This is strong near-side separation, with no evidence of a general gain loss in stereo. Before changing the mix, check intermediate angles and perceived comfort during head turns. These fixed extreme angles cannot establish whether the transition is smooth or whether the separation feels excessive on headphones.

The existing 061539-108 Rex and 072517-063 Compy captures each contain three centered contacts. Absolute differences between fitted channel energies were below 0.001 dB for every contact. Those recordings establish signal presence but cannot resolve which side a listener would hear.

## Isolated capture pair

Use two separate audio-enabled Windows development runs. Each uses the ordinary Rex route from Z 100.5 toward 110 with the listener at Z 94 and X −109. Only the initial listener heading changes. The side names describe the expected source direction.

| Arguments | Listener faces | World right | Expected stronger channel |
|---|---|---|---|
| `-csdev -cs-dino-mix-check -cs-dino-mix-left` | +X | −Z | Left |
| `-csdev -cs-dino-mix-check -cs-dino-mix-right` | −X | +Z | Right |

Each run writes listener.wav, steps.tsv and poses.tsv. Pose columns are sequence, expected side (−1 left, +1 right), listener XYZ, actor XYZ, listener forward XYZ, listener right XYZ and signed projection of the normalized listener-to-actor vector onto listener right. The fixture samples these world vectors on the actual listener at each observed start. Capture success alone establishes no channel direction.

From the repository root use the two actual recording directories in left, right order.

```powershell
python -B Tools/Audio/DinosaurSteps/verify_rex_direction.py "Builds/CrewPreview/DinosaurMixLeft/<run>" "Builds/CrewPreview/DinosaurMixRight/<run>"
python -B Tools/Audio/DinosaurSteps/test_rex_direction.py
```

## Acceptance and limits

The verifier independently recomputes distance and projection, checks both axes within 5° and requires at least 0.9 projection toward the expected side. Both recordings must have the same sample rate and ordered clip identities. Corresponding eye positions must agree within 0.2 m, actor positions and distances within 0.5 m.

Each 150 ms window reports raw stereo mix and fitted footstep energies as sums of squared PCM16 sample values per channel. The fitted waveform isolates the contact from stereo canopy. Each of six contacts needs at least 3 dB advantage, calculated as 10 log10 of expected over opposite fitted energy. Ratios are bounded to ±120 dB, including one zero channel. Two silent channels fail. Large ratios near a null do not measure physical speaker isolation.

In-memory controls transform both the recording and canopy reference, preserving the mono search and requiring all three identities and onsets to match. Swapping channels reversed every measured advantage (−31.38 to −37.37 dB). Duplicating the arithmetic mono mean yielded 0 dB for all six. The required bounds were at most −3 dB and within 0.001 dB of equality, respectively. Both failures of direction were expected. These are symmetry checks on the verifier. Swapping the reference too prevents a mismatched canopy from causing a spurious failure. Identical channels guarantee equal energies by construction. Neither control independently tests a mono game configuration, speaker wiring, headset processing, perceived localization, occlusion or live channel routing after the listener tap.
