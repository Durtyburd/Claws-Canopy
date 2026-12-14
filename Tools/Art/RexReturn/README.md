# Rex return skin and hull comparison

## Verified 12 m Rex return, 20261214-131841-863-UTC

From the repository root run `python -B Tools/Art/RexReturn/verify_pair.py Builds/CrewPreview/RexReturnChecks/20261214-131841-863-UTC`. Both summaries passed, as did the existing single-delivery verifier. This reader expects the measured 15 sphere/capsule shapes and supported witnesses. It checks trace identity and timing, pivots, hull bottoms and bounds, surface clearance arithmetic, four-weight totals, paired displacement and stride depth. For each retained vertex it projects onto every recorded axis segment and subtracts radius, checking the minimum against signed distance and live ClosestPoint within 0.02 mm.

Depths are positive downward in metres relative to the named surface at each point's own XZ. Gaps are distances outside the nearest hull in metres.

| Stage and vertex | Source depth | Baked depth | Nearest hull | Source gap | Baked gap |
|---|---:|---:|---|---:|---:|
| Pickup 2819, both Y minima | 1.51832 | 1.96893 | Hip_L | 2.40046 | 2.66677 |
| Pickup 2984, stride worst | 1.45499 | 1.85488 | Hip_L | 2.35642 | 2.58593 |
| Pad 935, source Y minimum | 1.08985 | 1.08965 | Root_M | 1.10109 | 1.10087 |
| Pad 934, baked Y minimum and coincident stride vertex 1028 | 1.07065 | 1.12232 | Root_M | 1.10283 | 1.15532 |

At pickup tick 1, the return road surface was Y 0.1156. The photo's 1,081 samples missed 114 mm of depth at vertex 2819. That vertex combines Knee_L 47.47%, Ankle_L 39.74%, Knee_R 8.11% and Ankle_R 4.68%. The copied pose adds 450.61 mm downward. The deepest measured hull bottom was Tail5_M at 0.46 mm below support.

At pad tick 1623 the processing platform was Y 0.15 under the selected vertices. Vertices 934 and 1028 have identical reported positions and weights on Spine1_M, Spine2_M, Hip_R and the cargo root. The copied pose adds 51.67 mm downward there. At 935 it raises the point by 0.20 mm. The deepest measured hull bottom across the pad snapshot was Spine2_M at 1.00 mm below its local support.

The fixture reported full 4,322-vertex reconstruction errors of 0.0121 and 0.0039 mm. Maximum rigidbody-to-source pivot differences were 0.0043 and 0.0026 mm. Maximum source-to-copy pivot gaps were 725 mm at Head_M and 300 mm at Ankle_L respectively. Neither maximum alone identifies the cause at the deepest vertex.

Both severe deficits persist when using source joints. Inspect the death-pose vertex offsets from their weighted pivots and local collider coverage before adjusting copied rotation limits. Pickup and pad involve different influences, and the prior bridge head witness cannot stand in for these measurements. RP01 contains selected points only. Independent checks cannot replay the full bake, reraycast the scene, certify all contacts or distinguish bad bind weights from inadequate coverage. No rig changes were made.

The existing graphical Windows development run with `-csdev -cs-rex-return-check` writes `pickup.pair.txt` and, if it reaches the pad, `pad.pair.txt` beside result.json. The ordinary transport verifier remains `python -B Tools/Ecosystem/rex_return.py <run-folder>`. Its pass does not imply good skin or valid pair files.

Use only RP01 VALID files. Match label, tick and net ID to result.json and motion.csv. Each file uses the existing PhotoAt bake in world metres. The source reconstruction applies the same fallen rest vertices, bind poses and weights to the original joint transforms. The copied reconstruction must match the complete bake within 0.0001 m. Bone zero is the cargo root. The other slots match unique copied bone names to joint names. Body-to-source and copy-to-source differences are logged separately.

Read the paired entries for the global minimum Y of each reconstruction and the deepest below-surface vertex from the existing sparse photo loop. Repeated indices appear once. A strideWorst of −1 means no sampled penetration. Minima by Y can differ from maxima by local depth. Compare negative clearance at each vertex's own XZ with the reported support name, hit point and normal. The ray selects the highest upward static hit in Y −5 to +5, including elevated structures. It does not prove contact. A hull bottom samples one low endpoint minus radius, so a slope or step can still touch elsewhere. The minimum signed primitive distance is negative inside a shape. Live ClosestPoint yields zero inside. Compare exterior values to detect discrepancies in shape reconstruction.

If both reconstructions are deep outside supported shapes, inspect fallen binding and hull coverage. If only copied geometry is deep, trace the first substantial pivot or rotation difference along its contributing chain. Check actual local support separately if a hull itself appears low. These two snapshots cannot establish the worst moving frame or the exact instant of death.
