# Rex return skin and hull comparison

## Offline alignment controls on the measured death pose

Run `python -B Tools/Art/RexReturn/alignment.py Builds/CrewPreview/RexReturnChecks/20261214-134715-442-UTC`. No game changes. This tests global registration, regional offsets and the extent of individual shapes. It uses a single frozen pose. Held-out points share the pose with the fit and do not test generalization to another animation or fall.

The script groups the 4,322 vertices by authored position rounded to 0.1 mm, averaging coincident samples in the frozen pose. It assigns entire 25 cm authored-space cells to evaluation when the SHA-256 of the cell tuple modulo three is zero. This leaves 872 of 2,467 groups for evaluation. The regional probes are geometric proxies in cargo axes, independent of the skin weights. Feet are below Y 0.6 split at X 0, head Z ≥4 and Y ≥2, tail Z ≤−4, torso |Z| ≤1.5 and Y ≥2. All other points only contribute to overall metrics.

Each fit uses five equally weighted pairs. Head_M, Root_M, Tail5_M and the two ankle shape centers correspond to the five training patch centroids. A proper 3D rigid least-squares fit rotated by 8.985° and translated by (−0.054, +0.063, −0.006) m. Allowing uniform scale gave 1.04864× and translation (−0.046, −0.052, −0.022) m. Both transform all 15 primitives and all 48 donor pivots together, leaving the captured mesh fixed. Uniform scale also scales radii. This minimizes center error only. The training RMS fell from 1.288 to 1.183 and 1.171 m.

| Held patch | Groups | Original p95 | Rigid p95 | Rigid + scale p95 | Original nearest donor pivot p95 |
|---|---:|---:|---:|---:|---:|
| Head | 159 | 2.005 | 1.528 | 1.376 | 1.550 |
| Torso | 168 | 1.634 | 1.569 | 1.511 | 2.015 |
| Tail | 34 | 0.639 | 0.983 | 1.031 | 0.801 |
| Left foot | 49 | 2.195 | 2.074 | 2.027 | 2.465 |
| Right foot | 62 | 2.074 | 2.138 | 2.079 | 1.944 |
| Other | 400 | 1.625 | 1.660 | 1.637 | 1.550 |
| All | 872 | 1.913 | 1.782 | 1.745 | — |

The first three distance columns give the 95th percentile in metres to the nearest of all 15 shapes. Pivot distances are to points without radii. Counts over one metre were 379, 333 and 308. Median gaps were 0.907, 0.840 and 0.790 m. Tail and right-foot coverage worsened under the scaled control.

### Distinguishing position from extent

Head-to-tail center distance was 9.121 m on the shapes and 9.845 m on the training patches, a 1.08 ratio. The ankle centers were 1.137 m apart versus 4.231 m between foot patches, a 3.72 ratio. Measured Toes_L and Toes_R donor pivots were offset from the corresponding patch centroids by −1.830 and +1.292 m along Z respectively (mesh minus pivot). The opposite offsets indicate a different stance. Surface centroids need not coincide with anatomical pivots.

| Single named shape | Original p95 | Centered on training patch p95 | Best possible lower bound on worst gap |
|---|---:|---:|---:|
| Head_M | 2.005 | 1.125 | 1.021 |
| Root_M | 1.760 | 1.657 | 1.447 |
| Tail5_M | 0.639 | 0.533 | 0.203 |
| Ankle_L | 2.401 | 0.707 | 0.535 |
| Ankle_R | 2.074 | 0.853 | 0.595 |

These are separate single-shape measurements. Independently translating each primitive without changing its size or orientation particularly helps the feet. Residuals remain large even there. For any rigid placement of a single shape, at least one of the two most separated held points must be outside by at least half the excess of their separation over the shape diameter. This bound applies only to that primitive. Several collaborating shapes can cover a patch differently. The root comparison is especially conservative because the spine also supports the torso.

### Gameplay implications

Keep the existing rig as the control. The uniform fit lowers the bottom from local Y −0.06954 to −0.16803 m. With unchanged root height on the observed Y 0.1156 road plane this would put the bottom about 48 mm below that plane if the same surface extends under the new point. This is a plane comparison only. No collision simulation ran. Moving or enlarging shapes can change initial contacts, resting roll, clearance on bridge rails, tow snags, pad placement and interaction with the truck when collision suppression ends. PrototypeCorpseHull.Activate recalculates mass center and inertia, so even unchanged mass does not preserve the haul pivot or angular response. The donor pivots also influence skin motion. A rigid realignment or uniform resize alone has poor support from these results. Future comparisons should keep the visible pose fixed and check contact, anchor position, clearance and shape-to-skin gaps on multiple independent death poses before any adoption.

## Measured full death pose, 20261214-134715-442-UTC

From the repository root rerun the checks with

```powershell
$run = 'Builds/CrewPreview/RexReturnChecks/20261214-134715-442-UTC'
python -B Tools/Ecosystem/rex_return.py $run
python -B Tools/Art/RexReturn/verify_pair.py $run
python -B Tools/Art/RexReturn/bind.py $run
python -B Tools/Art/RexReturn/full_rest.py $run
python -B Tools/Art/RexReturn/crosscheck.py $run
```

All five checks passed. One delivery credited $240. RFR1 payload SHA-256 was `8c08d7408c9ed896cf51a78247238049ee3557c15d0461e41f2773bb6bfd90c3`. All 48 donor transforms resolved uniquely. World-space replay of authored positions through inverse binds and the measured donor matrices reproduced all 4,322 frozen vertices within 0.00422 mm. A second calculation blending the matrices first and reversing the known staging yaw and translation gave a maximum local residual of 0.00400 mm. These checks share binary decoding and source assets. They validate registration at death without certifying anatomical fit or subsequent motion.

| Sample | Outside by >0.1 mm | >0.5 m | >1 m | Largest gap | Vertex 1927 |
|---|---:|---:|---:|---:|---:|
| Authored idle zero | 4,288 | 3,591 | 1,964 | 2.68228 m | 2.07436 m |
| Captured death | 4,288 | 3,587 | 1,964 | 2.68227 m | 2.07507 m |

Recomputing in cargo coordinates from each capsule midpoint, axial excess and transverse distance confirmed the world-space segment results. Exactly the same 1,964 vertex IDs exceed one metre in both poses. Maximum authored-to-death vertex motion was 105.65 mm. The largest gaps include coincident vertices 2819 and 2986 near Knee_L. Of those over a metre outside, 667 were nearest Head_M and 302 nearest Knee_L. These are nearest geometric regions, not bone ownership or a measure of surface area.

Vertex 1927 was 2.07507 m outside Root_M at death. It was not the pad minimum in this run. Pickup tick 1 vertex 2819 was 1.48213 m below the road on the source skeleton and 1.93400 m below on the copy. Pad tick 1597 vertex 2987 was 2.06356 m below the platform on source and 2.00451 m below on the copy. The lowest sampled hull bottoms went 10.68 mm below support at pickup and 1.59 mm at the pad. These local probes cannot exclude other contacts. The large skin gaps precede the fall and persist across the bind handoff. Prioritize the shape and pose mismatch between the supplied surface and retained donor hulls. The copied pose amplifies the pickup error but reduces it at the pad.

## Full authored coverage and registration

Run `python -B Tools/Art/RexReturn/registration.py Builds/CrewPreview/RexReturnChecks/20261214-133005-439-UTC`. Add `--map` to print every vertex as static, index, nearest shape, signed gap in metres, local XYZ. The reader resolves the actual TRexTarget prefab references, 48 donor bone names, saved inverse binds and 15 collider definitions. It inverts the orthogonal uniformly scaled matrices individually and transforms each primitive from bone space to the supplied mesh frame. Skin-to-cargo local transforms are identity. This reconstructs the derivative builder's idle-zero reference, separate from the later animated death pose.

The builder scales the supplied mesh to a 12 m length and retains the donor hulls. All 4,322 indexed positions match the source trex.glb transformation (−Z, Y, −X) × 12 within 0.0011 mm. Local +Z carries the broad end near Head_M and −Z the narrow end near Tail5_M. The frontmost metre has 438 vertices entirely on negative X (−1.796 to −0.223 m), whereas the head sphere is centered at X 0, Z 4.299 with radius 0.270. The rearmost metre has 27 vertices at X −0.129 to +0.528. The supplied pose has a lateral offset that simple length matching leaves intact.

| Idle-zero authored data | X range | Y range | Z range |
|---|---|---|---|
| Mesh | −2.501 to 2.501 | 0 to 5.659 | −6 to 6 |
| Combined shape bounds | −1.128 to 1.128 | −0.080 to 4.554 | −5.367 to 4.569 |

At this reference 4,288 vertices exceed the nearest shape by over 0.1 mm, 3,591 by over 0.5 m and 1,964 by over 1 m. Maximum gap is 2.68228 m at 2986 near Knee_L. Vertex 1927 lies at (0.15264, 5.63596, −0.78664), 2.07436 m outside Root_M. These are vertex counts, including seam duplicates, without area weighting. Positive distance alone is expected with simplified shapes. The metre-scale distances combined with observed clipping warrant review of regional fit.

The five RB01 death positions in 133005 differ from authored positions by 14.65–17.41 mm. Undoing the staged 270° yaw and root translation reproduces each saved local point within 0.02 mm. Primitive radii differ from authored values by under 0.0004 mm and endpoints by up to 74.6 mm between the two poses. This supports the current scale and axis conversion while showing local shape mismatch. No full death map or death measurement for 1927 exists for that specific run.

For newer runs with the same opt-in flag, `python -B Tools/Art/RexReturn/full_rest.py <run-folder>` reads death.rest.bin. Add `--map` for death, index, nearest shape, signed gap in metres, world XYZ. RFR1 records little-endian net ID, mesh ID, frame, vertex count, column-major skin world matrix, local float32 XYZ vertices, donor count and BinaryWriter names with match counts and unique world matrices. A SHA-256 digest covers the preceding bytes. The reader checks these against RB01 and the prefab, then independently skins the original derivative using its live weights and inverse binds. Missing donor transforms limit the independent replay only. The five-point RB01 reader also accepts the expanded six-point roster.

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
