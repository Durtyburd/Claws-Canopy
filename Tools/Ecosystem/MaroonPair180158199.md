# Compy comparison for seed 180158199

**Keep the 0.82 m default.** The extended search ran 649 times, accepted no routes and produced no landings. This pair provides evidence about rejected searches only. It did not exercise simultaneous extended searches or the cost of successful extended movement. The earlier [isolated shelf trial](MaroonPerf.md) remains a positive control.

## Reproduction and timing

From the project root, with the local CrewPreview results available, run

```powershell
$root = "Builds/CrewPreview/WildlifeChecks/MaroonNight-180158199"
python -B Tools/Ecosystem/compare_maroon.py "$root/baseline/20261214-063327-943-UTC" "$root/trial/20261214-063819-322-UTC"
```

Both expiry records show 1199.45959 simulated seconds and expiry frame 59973. All 59,972 observed intervals in each arm were 0.0199999921 seconds. The comparator now applies the fixture's absolute tolerance of less than 0.00001 seconds around 0.02, rejects nonfinite intervals and compares the two interval sequences exactly. All 15 starting roster rows matched by ID including five Compys. File order differed. The archived #26 single-actor shelf is not the current spawn of #26, which is a T. rex.

## Actual motion and likely rejection points

Both arms recorded the same 649 initial short searches at matching frames, IDs, states and positions. None was accepted. The trial followed each with one long search. It recorded no approvals, steps, releases or descent cancellations. The trial actors stayed at their preceding frame's coordinates for every attempt. Counts by actor were 478 for #29, 167 for #28, three for #27, one for #31 and zero for #30. Only one Compy searched per search frame.

I evaluated each trial search position against the serialized terrain triangles with `SpawnReview.review.ground(x,z)`. The gap is recorded root Y minus interpolated terrain Y. The prefab CharacterController radius is 0.11 m. The following are **offline support estimates**. The trace lacks the actual hit collider, normal and rejection branch.

| Actor | Root X, Y, Z in metres | Attempts | Slope | Gap |
|---|---|---:|---:|---:|
| #29 | 128.593933, 4.158952, 55.049812 | 436 | 57.73° | 0.11101 m |
| #28 | 129.679764, 4.415787, 55.051700 | 158 | 61.81° | 0.13785 m |
| #29 | 130.434937, 4.623916, 55.042435 | 35 | 61.81° | 0.13736 m |
| #29 | 130.391800, 4.629444, 55.029910 | 4 | 61.81° | 0.13070 m |
| #29 | 126.510345, 3.702959, 55.049103 | 1 | 57.73° | 0.11101 m |

These 634 attempts exceed the support gap limit on the terrain model. The other 15 have walkable terrain normals (8.41–17.69°), so the steep-origin requirement would exclude them. Both checks precede the longer corridor search. No observed evidence supports widening the range further. At the last night sample #28 and #29 were alive with hunger and thirst at 1.000 in both arms.

## Divergence and attribution

- Before the first extension attempt, overlap totals already differed for #28 at frame 55 (30 baseline, 27 trial). Ray counts differed for #29 at frame 10100 (636 and 657). These count all scoped habitat calls inside Move. They cannot isolate a single search.
- The first extension attempt was #27 at frame 12876, about 257.52 s. No equal-time night sample differed before that search. The lower-frequency CSV schedules first differed at 58.10 versus 58.12 seconds. Of 1,199 sample times, 414 differed by 0.02 s. A raw row comparison can misidentify both the actor and the first difference.
- At equal sample times a stall timer first differed for #32 at 299.32 s. By 522.44 s the T. rex had different goals and #23 had different positions. Compy frame states matched through frame 38284. At 38285 #27 drank in baseline and fled in trial. Positions first differed at 38316. Trial #27 died at 38330 and was recorded as a predation victim. Five baseline and four trial Compys survived. No extended movement occurred, so the extra death cannot be attributed to a longer descent.

## Measured performance

| Metric in µs | Baseline p95 / maximum | Trial p95 / maximum |
|---|---:|---:|
| Summed Compy Move across all frames | 127.8 / 8786.1 | 125.7 / 4095.3 |
| Summed Compy Move on search frames | 1798.3 / 3204.5 | 1934.5 / 3509.4 |
| Wall interval between observer samples per frame | 4967.8 / 114705.3 | 5299.6 / 13215.1 |

The median paired difference for the searching actor's entire Move was +16.1 µs. Both largest summed Move spikes occurred outside search frames (54268 baseline, 57819 trial). Different query work before exposure, different survivors, and separate process timing prevent attributing the difference to the extension alone.

Next, replay the first two roots with real collider diagnostics. Record the support identity, measured gap, clearance and exact rejection branch before considering any change. Preserve the existing support, obstacle and drop checks. For adoption evidence, include a verified eligible start and multiple eligible actors with simultaneous searches.
