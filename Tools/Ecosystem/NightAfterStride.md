# WildlifePreview full night after the bank and clearance fixes

The host reported PASS at 00:17:41 UTC on December 14, 2026. NightAfterStride.log confirms 1,200 simulated seconds. Each CSV contains 1,197 complete snapshots of 13 actors. Neither produced analyzer issues. The second recording predates the steep-ground and undercut recovery changes.

| Measure | Baseline −1719103292 | After stride −1539486963 |
|---|---:|---:|
| Survivors | 11 | 8 |
| Hungry survivors | 10 | 4 |
| Thirsty survivors | 9 | 6 |
| Unique predation victims | 2 | 5 |
| Walking stall episodes | 152 | 103 |
| Flagged samples with no usable heading | 4,293 | 1,577 |
| Flagged samples with an accepted heading | 1,062 | 275 |
| Longest fixed Rest with needs, seconds | 6.02 | 819.66 |

Different seeds, victims and time alive prevent attributing these differences to movement changes. The second night ended with three Raptors and one each of Iguanodon, Parasaurolophus, T. rex, Compy and Pachycephalosaurus. Predation first appeared for Compys #23, #27, #25 and #26 at 11.02, 257.55, 376.84 and 587.47 seconds, then Pachy #28 at 1,161.38 seconds.

## Surviving animals in the second night

Each heading column sums elapsed sample intervals ending in a walking stall flag, rounded to 0.1 seconds. The timer first flags at five seconds. Earlier unflagged intervals cannot be assigned a heading from the flag alone. An accepted heading records steering intent. Actual contacts were unavailable.

| ID | Zero heading (s) | Accepted heading (s) | Episodes | Longest timer (s) |
|---|---:|---:|---:|---:|
| 17 | 0 | 7.0 | 1 | 11.0 |
| 18 | 0 | 4.0 | 2 | 6.0 |
| 19 | 0 | 33.1 | 4 | 21.0 |
| 20 | 0 | 76.2 | 22 | 18.1 |
| 21 | 1.0 | 36.1 | 7 | 21.1 |
| 22 | 0 | 32.1 | 17 | 8.0 |
| 24 | 930.9 | 1.0 | 8 | 391.3 |
| 29 | 0 | 62.2 | 12 | 17.1 |

Compy #24 stayed at (−34.454, 4.955, 20.973) from 243.53 through 1,199.50 seconds. Timer resets split a prolonged stationary interval. Feed accounted for 783 flagged observations. #20 and #22 instead accumulated many shorter stalls.

Raptor #17 stayed in Rest at (−24.790, 0.812, 25.691) from 379.84 through 1,199.50 seconds. All 818 samples met the hunger threshold and 702 met the thirst threshold. The trace lacks movement mode and interrupt counts. See [Rest analysis](RestAnalysis.md) for the next recording.

WildlifePreview CSV SHA-256 `0BC535B558617F221EF5006E41B87D7F712A88D054F0CFF517420B6388BB358D`.
