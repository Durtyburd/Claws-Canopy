# Rex return skin and hull comparison

## Death bind and follow-up, 20261214-133005-439-UTC

The lead's graphical Windows development run used `-csdev -cs-rex-return-check -cs-rex-bind`. The extra flag adds three bounded RB01 files, 31,685 bytes combined in this run. Death tick 0 is a marker immediately after activation, before the two-second settle. Pickup and pad use the original photos at ticks 1 and 1597. Recheck the existing files from the repository root with

```powershell
$run = 'Builds/CrewPreview/RexReturnChecks/20261214-133005-439-UTC'
python -B Tools/Ecosystem/rex_return.py $run
python -B Tools/Art/RexReturn/verify_pair.py $run
python -B Tools/Art/RexReturn/bind.py $run
```

All passed. The single $240 delivery establishes transport success only. RP01 recorded the worst full-mesh Y and stride depth at each photo. RB01 followed five fixed vertex indices from the earlier run, including coincident 934 and 1028. Death reference points are frozen rest vertices transformed to world space. Later references come from the existing bakes. Each via row evaluates one bone at full weight without touching the rig.

The replay used the measured root COM and 14 copied joint positions. Inverse-bind pivots agreed with copied positions within 0.009 mm. Root COM was within 0.002 mm of the root capsule midpoint. For the four nearest sites the algorithm uses the fifth squared distance minus each squared distance, divided by that site's squared distance plus 0.0036 times squared body length, then normalizes. Maximum absolute weight error was 0.00000219. The script checks rest and mesh identity, all 15 death predictions per point, the two blended reconstructions at each stage and matching RP01 records where present.

| Vertex | Nearest death site | Distance to site (m) | Nearest death shape | Outside shape (m) |
|---|---|---:|---|---:|
| 2819 | Knee_L | 2.95563 | Knee_L | 2.68227 |
| 2984 | Knee_L | 2.86599 | Knee_L | 2.59599 |
| 934 and 1028 | Spine1_M | 1.78429 | Spine1_M | 1.32529 |
| 935 | Spine1_M | 1.72391 | Root_M | 1.13248 |

At pickup vertex 2819 was 1.52033 m below the road on source joints and 1.97441 m below on the copy. The copied left ankle contributed 0.33013 m of the additional 0.45408 m descent. Even the highest of the four individual source predictions was Y −0.68182 m, below the observed road Y 0.1156 m. Every convex blend of those four predictions remains below that plane. Renormalizing the two left influences alone would raise the copy by 0.07487 m to Y −1.78394 m. This is a single-point sensitivity test. It does not assess adjacent triangles or sample new ground coordinates.

At the pad the pose changed. Baked Y was 0.26752 m at 934/1028 and 0.15925 m at 935. These are world coordinates, with no independent local ground ray at those fixed points. The new minimum was vertex 1927, outside the five selected indices. Its Tail1_M, root, Spine1_M and Tail3_M blend was 2.04028 m below the processing platform on source and 2.02747 m below on the copy. No death clearance was captured for 1927.

The measured skin already extends far beyond its nearest supports at death. The weighting formula reproduced the recorded influences, but proximity alone does not establish anatomical correctness. Before choosing any correction, compare the entire death mesh to physical supports and check model-to-rig registration. The five points cannot establish whether missing shape coverage, misaligned pivots or the live geometry account for the rest of the silhouette.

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
