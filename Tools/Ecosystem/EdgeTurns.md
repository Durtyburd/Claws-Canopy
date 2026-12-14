# Compy turns at the east bank

**Initial comparison before the forward-step check.** Moving along the checked heading prevented steep entries in these offline cases. Applying it to every Compy turn also stopped progress during repeated turns. A 0.05 m sample interval alone did not prevent the recorded entries. The next useful check is an isolated packaged replay of these turns with actual forward, accepted heading, requested motion and controller displacement recorded together.

## Evidence from both nights

The [paired nights](MaroonPair180158199.md) have identical frame-by-frame XZ coordinates over both approaches. Angles below are estimated by tracing the first moving segment back at 145°/s to the start of a steering interval. The recordings do not include per-frame facing or a log of individual accepted directions. The terrain boundary comes from the saved triangles, not a live collider measurement.

- **#29** was stationary at (128.758224, 4.288677, 54.8303452). Drink changed from the site near (139, 64.111) to (54, 64.645) in XZ. From frame 33340, estimated facing +28.29° from +Z, first movement was 33347. The first steep triangle was reached at **33359**, between Z 54.94316 and 54.95531. Z crossed 55 later at 33365. The 11 rays and eight overlaps at 33367 are consistent with steering, but the trace does not directly record a successful search. At 667.46 s the night sample matches the rounded frame 33373 root, with intended XZ (−0.550, −0.835) while actual Z was still increasing. Motion stopped at frame 33375, followed by 436 rejected extended attempts at that root.
- **#28** started the modeled interval at frame 50325 near (129.587173, 4.471342, 54.89778). The Drink site was near (129, 62.943) with sampled heading (0.999, −0.032). Estimated starting facing was −7.85°. First movement was 50328 and first steep support **50336**, from Z 54.94921 to 54.96165. The final stationary root at 50342 saw 158 rejections.

In both cases the current Walk branch turns toward the accepted direction but spends speed along the still-rotating forward vector. CanStep tests the proposed straight line. Smaller gaps along that line leave the turning arc untested.

## Four offline comparisons

Run `python -B -m unittest test_edge_turns test_escape_stride` from Tools/Ecosystem. The harness extracts Wildlife and ForestHabitat into memory. It stages the Drink destination with the real approach timer, tests both avoidance orders and uses saved terrain, nearby redwood geometry and a synthetic ground-following motor. The checked variant uses the existing bank travel branch, including its 0.98 alignment gate and length cap. The finer variant limits CanStep spacing to 0.05 m throughout these Compy traces, without changing slope, clearance or water gates.

Each variant covers two poses × thirteen initial yaws (inferred plus 30° increments) × two avoidance orders × four rates (30, 50, 60, 120 Hz). Stop at the first steep triangle, a Drink reset, 1.45 m horizontal displacement or six seconds. Displacement is a local test endpoint, not proof of reaching water. Query totals include different amounts of travel before stopping.

| Variant | Steep entry | Drink reset | Displaced | Displaced closer to goal | Ground rays | Overlaps |
|---|---:|---:|---:|---:|---:|---:|
| Current | 80 | 32 | 96 | 64 | 19,653 | 16,064 |
| Finer spacing | 80 | 32 | 96 | 64 | 34,494 | 31,317 |
| Checked heading | 0 | 5 | 203 | 100 | 55,447 | 46,811 |
| Both | 0 | 5 | 203 | 100 | 113,488 | 104,852 |

At 50 Hz with the inferred yaw and positive avoidance order, current steering matched both entry frames. Maximum horizontal error through entry was 0.13 mm for #29 and 0.614 mm for #28. These are fits to the observed motion, not independent validation of the motor. Finer spacing changed one #28 reset trajectory at 30 Hz without changing any outcome category.

Checked #29 advanced only 0.396 m toward the site in five seconds before reset, with 22 heading changes exceeding the test's direction-change threshold (dot product below 0.99). Checked #28 displaced 1.456 m but ended 0.336 m farther from the site. All 103 checked #28 displacement cases lost goal progress. Combining both changes retained these issues.

## Turn controls and limits

Straight and fixed 180° turns reached the displacement endpoint at every tested rate. At 50 Hz the first U-turn movement shifted from tick 31 to 58 with checked travel. On a flat synthetic course reversing the destination every 0.4 s from a perpendicular start held checked travel stationary for six seconds at every rate. Current steering displaced at least 1.45 m. That artificial reversal isolates the alignment delay and does not establish how often live targets change.

These tests do not reproduce Unity contacts, the full herd, real-time site selection or a complete water route. A narrower hazard-specific test should retain steering and interruption behavior and check progress after the turn as well as edge avoidance. No production policy or trigger threshold is proposed here.


## Check the actual step during a turn

Compys now check the proposed horizontal step along their current forward vector when it differs from the chosen heading. A rejected step resets speed while the animal continues turning. Water and overhang movement already use the checked heading and retain their own rules. Other species are unchanged.

The 208 serialized approaches had zero steep entries, 192 displacements of at least 1.45 m and 16 goal resets. The 12 flat controls matched the original first and last movement ticks, displacement and path length. Movement does not guarantee goal progress. At 50 Hz the inferred #28 case ended 0.24 m farther from water.

The Windows development check used the same guard in the isolated turn arm before adoption. Use -csdev -cs-wildlife-check -cs-wildlife-night with one of -cs-maroon-baseline or -cs-maroon-turn in separate processes. Compare the timestamp folders with compare_maroon.py BASELINE TURN --turn. Historical baseline and extended-search arms explicitly disable the new check.

Seed 180158199, 063327 baseline vs 065259 turn, 59,972 matched frames, 15 identical starting roster entries. Across five Compys the check rejected 1,078 of 32,467 tested steps. Short descent searches fell from 649 to 12. Neither arm completed a descent. The longest sampled interval of attempted walking within half a metre fell from 191 to 19 seconds. Longest unchanged XZ including intentional stops fell from 531.94 to 12.70 seconds. Summed Compy Move p95 rose from 127.8 to 138.1 microseconds. Paths diverged and #27 did not survive the entire turn run, so raw totals do not represent equal exposure. This comparison cannot establish performance or successful drinking across all seeds.
