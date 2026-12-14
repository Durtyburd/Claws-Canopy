# Raptor bed clearance

## Production design comparison using four poses

For art review, **test a dedicated full-scale cargo pose** using the existing Raptor mesh, with a fitted support and restraint and a deliberate handoff into and out of the pose. The present rigid examples do not establish a production fit. Straps around the unchanged frozen poses would leave the measured crossings in place. A direct pose swap could visibly change the fall, orientation and anchor at secure or release.

Run `python -B Tools/Art/BedFit/design.py` from the project root. The script reads the four secured BDF1 meshes with matching topology, keeps their dimensions and uses the fixed 152222-571 BV01 camera for every projection. It computes minimum horizontal width from the convex hull edge normals without a placement grid. Width minima allow yaw in the existing pose only. The original placements and the earlier clear witness are controls. The comparisons use a few fixed layouts and no solver or game changes.

| Capture | Original width × height × length (m) | Narrowest width × corresponding length (m) | Yaw |
|---|---|---|---:|
| 130318-122 | 1.291 × 2.135 × 2.719 | 1.269 × 2.741 | +23.46° |
| 130501-311 | 2.099 × 2.516 × 1.265 | 1.214 × 2.108 | −69.81° |
| 130518-711 | 1.932 × 2.319 × 1.812 | 1.415 × 2.271 | +61.47° |
| 152222-571 | 1.545 × 1.449 × 2.589 | 1.473 × 2.708 | +11.59° |

The smallest rectangular space that accepts each original orientation independently after recentering is 2.099 × 2.516 × 2.719 m. Two or three separate identical rectangular bays of that width require 4.198 or 6.297 m side by side. The narrowest captured proxy requires 1.214 × 2.516 × 2.108 m for one, or 2.427 and 3.641 m total width for two and three. These are tight bounding boxes before straps, cradle, clearance or motion. The proxy is narrow but tall, reaching truck Y 4.116 when placed at Y 1.600. A differently articulated pose or interleaved outlines need not obey these box widths. The chassis is 2.60 m wide. Three equal nonoverlapping rectangular lanes would allow 0.867 m each before hardware and shell intrusions. No change to capacity or overhang rules follows from these comparisons.

### Static results from the same camera

Stock uses the original three slot positions in order. The restraint control keeps each captured orientation but independently centers its bounds in equal lanes across 2.60 m, at Z −1.55 and minimum Y 1.60. It represents an ideal support with zero thickness and no added obscuration. The compact control uses the same lanes with duplicates of the narrowest unscaled pose. Neither control includes modeled restraint art. The original pose rows enumerate all ordered combinations, including repeats. A layout counts as a body conflict if any pair crosses.

| Option | Loads | Layouts with body conflict | Layouts with truck crossing | Geometric visibility |
|---|---:|---:|---:|---:|
| Stock | 1 | 0/4 | 4/4 | 24.6–33.0% |
| Stock | 2 | 16/16 | 16/16 | 15.7–32.1% |
| Stock | 3 | 64/64 | 64/64 | 21.9–36.0% |
| Recentered restraint | 1 | 0/4 | 4/4 | 85.9–96.3% |
| Recentered restraint | 2 | 9/16 | 16/16 | 64.4–85.2% |
| Recentered restraint | 3 | 64/64 | 64/64 | 52.2–74.1% |
| Compact centered | 1 | 0/1 | 1/1 | 99.9% |
| Compact at X ±0.65 | 2 | 0/1 | 1/1 | 83.1% |
| Compact at X 0 and ±0.867 | 3 | 0/1 | 1/1 | 73.2% |
| Compact at X 0 and ±0.693 | 3 | 1/1 | 1/1 | 67.8% |

The denominator sums each body's projected pixel count in isolation. A pixel contributes once to the nearest body in front of the shell. This measures overlap between bodies as well as truck occlusion. It assumes opaque two-sided triangles, no scene occluders and no restraint pixels. Only the original 152222-571 stock view has matching four-way color evidence. Recentered layouts clear the chassis box but still cross the artwork. The compact single crosses truck face 1892 despite only nine hidden pixels out of 11,306. The two compact skins span 2.514 m and clear each other, but both cross the shell. The farther body retains 5,686/9,489 pixels and the nearer 13,558/13,661. The equal-lane triple extends 0.173 m beyond each chassis side. Bringing both outer bodies just inside the chassis creates two pair crossings. All three bodies intersect the shell in both triples.

The previous +75° 130501 single at COM (0.20325, 2.47866, −1.64137) remains a useful one-body reference. No detected shell crossing and 10,740/10,740 projected pixels visible coexist with 61 mm to the visible deck under the low point, an off-center support warning and a 0.197 mm camp top deficit. Moving copies to stock X spacing with that yaw and height gave one pair crossing for two bodies and two for three, with every body crossing the truck. No new motion search was performed.

### Art and validation still needed

* Author a lower, tucked pose with a deliberate tail path, leg and claw clearance, natural neck bend and room for the actual boom. Preserve scale and inspect folding, texture stretch and self-contact. The measured proxy comes from a frozen capture.
* Model a visible support surface and strap paths with finite thickness, a readable attachment to the truck and separate silhouettes for neighboring loads. Check the constrained three-load arrangement before polishing a single pose.
* Match the incoming and outgoing root and limb positions during secure and release. A new posed representation would need to preserve the original cargo identity and match host and guest presentation. Verify the camera views, moving offsets, release continuity and all occupied slots with the actual art. None of these static projections measures gameplay contacts or proves a supported fit.

## Same-view shell controls

### Verified 20261214-152222-571-UTC

At secured tick 64, frame 231, the truck obscured about **68% of the Raptor silhouette in this inspection view**. The visible dark strip at the rear is primarily the tail. It disappears in the cargo-off image. Hiding the shell exposes the torso, head and folded legs below the boom. With both suppressed the road and vegetation remain visible. All four 960 × 540 images were inspected. Both recorded shadow modes were On. The camera and COM checks passed against secured.bdf. The original run recorded one delivery.

From the repository root run `python -B Tools/Art/BedFit/visibility.py Builds/CrewPreview/ReturnHaulChecks/20261214-152222-571-UTC` and `python -B Tools/Art/BedFit/read_fit.py Builds/CrewPreview/ReturnHaulChecks/20261214-152222-571-UTC`.

| Minimum channel change | Cargo pixels with shell / without | Lost with shell | Lost with nearer truck geometry | Changed outside silhouette with shell / without |
|---|---:|---:|---:|---:|
| 1 | 3,244 / 5,893 | 2,649 | 2,649 | 63,591 / 44,916 |
| 4 | 1,883 / 5,893 | 4,010 | 4,009 | 177 / 137 |
| 12 | 1,810 / 5,893 | 4,083 | 4,012 | 0 / 0 |

Independent depth projection put the truck in front at 4,012 of 5,893 cargo pixels (68.08%). The four-level image comparison lost 4,010 (68.05%). One-level differences also occur extensively across the background. At twelve levels the mask misses 71 geometrically exposed pixels. The agreement at four levels supports the estimate for this camera and pose only.

Physical overlap is a separate finding. At secure, 2,696 of 4,988 baked vertices were more than 0.1 mm inside the chassis box and none inside the cab box. Cargo face 1142 crossed truck face 583 near (−0.7092, 1.1130, −1.4852) in truck coordinates. The root-aligned displacement from presecure tick 39 was at most 0.0046 mm. Hiding the shell reveals the pose but does not resolve that intersection. The screenshots alone do not establish whether narrow silhouette spikes are authored details or deformation.

### Capture and interpretation

In the existing Windows development `-csdev -cs-return-haul-check -cs-bed-fit` diagnostic only, the secured inspection frame keeps the original `secured.png` and BDF1. After that PNG, three further renders use the same camera without a yield. The active truck artwork is identified by its direct child name, transform, mesh index count and TruckPaint material. Only the shell renderer and fallen skin change visibility. Shadow casters stay in the shadow pass and noncasters stay off that pass. A finally block restores shadow modes, visibility overrides and the active render target. No colliders, hierarchy or material properties change.

| Shell | Cargo visible | Cargo suppressed |
|---|---|---|
| On | secured.png | secured-cargo-off.png |
| Off | secured-shell-off.png | secured-both-off.png |

After restoration the 232-byte secured.view records BV01, tick, frame, net ID, mesh ID, original shell and cargo shadow modes, column-major camera view, projection and truck world matrices, and world COM. Run `python -B Tools/Art/BedFit/visibility.py <run-folder>` with Pillow. The reader checks BDF1 identity, pose, photo tick, camera aim and image dimensions. At each pixel center it compares projected depths from the posed cargo and the truck GLB with two-sided rasterization. For each shell state, toggling cargo isolates its color contribution. Within the projected cargo footprint the reader reports changes at maximum RGB channel differences of at least 1, 4 and 12 out of 255. Lost pixels respond to cargo with the shell hidden only. Check how many of those lie behind the truck and inspect the outside-footprint counts for unrelated changes.

The difference masks measure color response in this one inspection view. Similar colors, antialiasing, shadows, transparent effects and background differences can affect counts. The geometric comparison omits other scene objects. A whole-image difference between the two truck states alone cannot identify the cargo. Neither result establishes physical support, other camera angles or moving visibility.

The older three BDF1 runs lack the additional controls. Use `--legacy` for a geometric estimate only, with the nominal level camera looking at COM from (+6, +3.5, −2), 55° vertical field of view at 960 × 540. The nearer shell covered 5,601 of 7,644 projected cargo pixel centers in 130318-122, 4,411 of 5,847 in 130501-311 and 3,456 of 5,158 in 130518-711. These are independent poses. A new run has its own BDF1.

## Single-load rotations with three measured BDF1 poses

Run `python -B Tools/Art/BedFit/rotation.py` for the bounded screen and `python -B Tools/Art/BedFit/witness.py` for the specific examples below. The latter is independent of search timing. Only the frozen mesh is transformed. No articulation, capacity, deck envelope or overhang policy changes. A yaw preserves the arriving roll and pitch. Tipping about truck X or Z first changes how the whole body rests. Neither move is performed by the existing slot logic.

The grid includes both envelope endpoints and keeps the full mesh within X ±1.3042, Z −3.10 to 0. Each placement puts the lowest vertex at chassis Y 1.60. The static screen requires at least one lowest vertex over the chassis footprint X ±1.30 and Z ±2.60 and no strict triangle crossing with the truck shell. This is a geometric check only. Motion columns retain static survivors with XZ containment and no detected shell crossing at turn, camp and dock. The final column additionally requires every minimum Y ≥1.60 with no allowance for submillimetre error. Gaps were rounded to 0.0001 mm for the grid comparison. No minimum-height correction is applied while moving.

| Run | Orientation | Tested | Low point off chassis | Static clear | Motion shell clear | Motion shell + top |
|---|---|---:|---:|---:|---:|---:|
| 130318-122 | Yaw | 1,002 | 0 | 97 | 63 | 0 |
| 130501-311 | Yaw | 2,816 | 6 | 64 | 38 | 0 |
| 130518-711 | Yaw | 2,040 | 0 | 58 | 44 | 0 |
| 130318-122 | Tipped, partial | 2,078 | 180 | 155 | 124 | 6 |
| 130501-311 | Tipped, partial | 1,766 | 189 | 130 | 82 | 0 |
| 130518-711 | Tipped, partial | 2,110 | 329 | 66 | 40 | 6 |

Yaw search completed at 15° increments and ≤120 mm translation steps. Tipped search used 30° yaw steps and ≤180 mm translation steps after X rotations −90°, −45°, +45°, +90°, 180° or Z rotations ±45°, ±90°. Each run and mode was capped at 25 seconds of search or 6,000 placements. Tipped runs reached the time cap during the 38th, 63rd and 67th candidate orientation respectively, so counts depend on machine speed. Untested combinations remain open.

The motion model transforms each replacement orientation by the measured truck-local root rotation delta, then adds the measured COM displacement from secured. Replaying each original mesh this way reproduces all recorded points within 0.1 mm. A second check in witness.py adds (rotation delta minus identity) times the slot displacement from stock, approximating the effect of changing the lever arm. Neither model simulates actual truck response or motion between photos.

| Run | Yaw | Candidate COM (m) | Camp Y below top, fixed / adjusted offset (mm) | Downward shell distance at lowest vertex, secured |
|---|---:|---|---|---:|
| 130318-122 | +30° | (−0.17374, 2.53560, −1.32550) | 0.182 / 0.282 | 65 mm |
| 130501-311 | +75° | (+0.20325, 2.47866, −1.64137) | 0.197 / 0.338 | 61 mm |
| 130518-711 | +75° | (−0.04574, 2.50713, −1.68297) | 0.137 / 0.213 | 51 mm |

These examples stay inside the envelope with no detected shell crossing under either offset model. They miss the strict top gate and leave a visible surface gap under the measured low point. A single downward ray does not measure minimum distance over the whole body. Raising the body further would remove the initial chassis contact.

Tipping −90° about X then yawing +30° on 130318 cleared the first model, but the adjusted offset crossed truck face 1482 at turn and camp. The −90° X, +90° yaw case on 130518 passed both shell and height checks. Its lowest point began only 0.8 mm inside the rear chassis edge and moved 46–54 mm beyond that edge at turn and camp. Vehicle envelope containment alone misses this loss of support.

For all three meshes at all ten initial tilt choices, witness.py projects the vertices within 1 mm of minimum Y onto the horizontal direction from the recorded cargo root COM to the lowest vertex. Every projection was positive, even including vertices off the chassis. Minimum separation across the 30 cases was 60.69 mm. The yaw-only separations were 350, 191 and 319 mm. Yaw and translation preserve this separation, so no sampled skin contact patch surrounds the anchor projection. This is a balance warning. BDF1 does not establish the complete mass-weighted articulated COM, physical contact manifold or restraint forces. Secured cargo is kinematic and ignores truck contacts. No independently supported in-motion fit was demonstrated. The evidence supports geometric clearance for one body in some rotated poses only.

From the project root run `python -B Tools/Art/BedFit/screen.py`. Uses the current scene, winch slots, truck_sightlines GLB transform and existing CrewPreview captures. Distances are metres in truck axes (+Z toward cab). No scene or game writes.

## Truck geometry

Slot COM Y 1.10 and Z −1.25. The solid chassis spans X ±1.30, Y 1.00–1.60 and Z ±2.60. All three target points are 500 mm inside its upper face. Cab front spans Z 2.00–2.40. Wheel proxy tops are Y 1.00. The rendered shell spans X ±1.3042, Y 0–3.3367, Z ±3.10.

| Slot X | First surface above COM | Next surface Y | Vertical clearance above chassis to next surface | First shell hit on level photo ray to COM |
|---|---:|---:|---:|---:|
| −0.65 | 1.5288 | 2.0280 | 0.4280 | 87.67% |
| 0 | 1.5281 | none | open on ray | 83.72% |
| +0.65 | 1.5288 | none | open on ray | 91.72% |

Visible deck is approximately 428–429 mm above the target. At Z −1.60 both outer rays encounter material at Y 1.6805. At Y 1.61, Z −1.25 lateral surfaces occur at X −1.0258, −0.7151, +0.7030 and +1.0258. A clear vertical ray says little about a wide load. Photo rays use the idealized (+6,+3.5,−2) camera offset. They demonstrate geometric occlusion of the target, without predicting material opacity or pixel coverage.

## Actual ReturnHaulChecks on 2026-12-14

| Run | Box hits out of 1,247 at secured / turn / camp / dock | Estimated low Y at secured | Lift to chassis top | Root minus COM at final reel and first bed |
|---|---|---:|---:|---|
| 125228-117 | 474 / 474 / 474 / 474 | 0.24018 | 1.35982 | (0.9114, 0.2989, −0.1685) |
| 125321-582 | 400 / 399 / 400 / 400 | 0.22008 | 1.37992 | (0.9555, 0.1643, 0.0915) |
| 125338-156 | 370 / 370 / 370 / 370 | 0.26068 | 1.33932 | (0.9688, 0.0484, 0.0862) |

Every fourth vertex, combined boxes including contact within 0.1 mm. Estimated local heights subtract truck origin from world low assuming level truck. The lowest unsampled point may need more lift. All 15 parts were frozen during secure transport. Peak slot error was 62.79 mm in motion. The root offsets already differ before secure and persist into bed placement. The fallen skin is bound at death. Truck-relative freezing preserves the arriving orientation. Sparse traces lack roll, pitch and per-vertex correspondence to test shape changes.

## Independent translation screen

LeftHandoffChecks 20261214-080051-512-UTC original full Raptor skins recentered on ROOT physics site, fixed source axes, no refit or rotation. These poses approximate possible rolls. No matching to hauled specimens is implied.

| Pose and physics step | X × Y × Z | Lift from nominal to min Y 1.60 | Left / right outward overhang at respective outer slots | XZ samples |
|---|---|---:|---|---:|
| Idle 90 | 1.9565 × 1.0524 × 2.6784 | 0.9539 | 0.2464 / 0.4016 | 150 |
| Idle 150 | 1.9233 × 1.1570 × 2.5212 | 1.0433 | 0.2355 / 0.3793 | 195 |
| Attack 150 | 1.7108 × 0.9692 × 2.7539 | 0.8555 | 0.2101 / 0.1922 | 152 |
| Attack 250 | 1.5779 × 1.3643 × 2.9001 | 1.3536 | 0 / 0.3419 | 110 |

No center-slot or longitudinal overhang at stock XZ within the generous rear envelope X ±1.3042, Z −3.10 to 0. This is a single-layer screen only. Every pose at every stock slot crossed the truck GLB at nominal and independently lifted heights. Even after lifting, all 12 crossed rear faces wholly above 1.85 and behind Z 0, consistent with the crane assembly. The welded mesh has no reliable component labels. Lifted poses clear the cab and wheel proxies by axis separation. Low-pose wheel intersections were not classified separately.

All 607 fully contained grid positions (endpoint inclusive, ≤50 mm spacing) crossed the visual truck at each minimum Y of 1.60, 1.65 and 1.70. Extra lift may cause hovering. No single clear sample remained for pairs or triples. Independently, adjacent bodies at 0.65 pitch crossed for all 16 ordered pose pairs both nominal and lifted. At 1.30 pitch, 10/16 nominal and 9/16 lifted crossed. Thus even with truck interference ignored all three stock slots together conflict in these poses.

The test requires a segment piercing a triangle interior in either direction. It can miss touching, coplanar overlap and containment. It prints face witnesses for stock slots. Neither spacing nor these four poses exclude every continuous translation. No stacking, overhang allowance, capacity or solver change follows from this screen.

## Measured full mesh, 20261214-130318-122-UTC

All five digests, tick matches, identity and root/COM checks passed. At tick 37 the incoming COM was (−0.8029, 0.5226, −6.3782), clear of truck. At tick 62 COM was (−0.65, 1.10, −1.25). Maximum per-vertex change after translating COM was 0.0056 mm. At turn it reached 11.10 mm, yet after removing rigid root motion every snapshot stayed within 0.0061 mm of presecure. Physics versus transform pivot gaps stayed below 0.004 mm. Placement of the arriving pose explains the overlap in these samples.

Secured bounds (−0.9766, 0.1644, −2.9338) to (0.3141, 2.2994, −0.2146) were fully within the rear XZ envelope. Strict chassis insets over 0.1 mm affected 1851 / 1851 / 1847 / 1851 of 4988 vertices at secured / turn / camp / dock. Zero cab hits. All four crossed the visual shell including high rear faces. At secure the high rear witness was cargo face 2430 against truck 3203 at (−0.8483, 1.9090, −1.4440). Lifting 1.4356 m to chassis top still crossed truck face 1899 at (−0.7875, 2.2261, −1.3693). All 252 contained XZ placements at each of the three heights crossed. Shifting to the right stock slot adds 0.3099 m lateral overhang.

## Comparison of three measured poses

All 15 snapshots passed the reader checks. Incoming bodies were clear of the truck. After securing, every photo showed a shell crossing and chassis penetration, with no cab hits. Maximum physics to transform pivot gap was under 0.004 mm. All three reached the same target COM (−0.65, 1.10, −1.25).

| Run | Reel → bed tick | Size X × Y × Z (m) | Chassis vertices at secured / turn / camp / dock | Max change after COM translation at secure (mm) | Peak root-aligned change across photos (mm) |
|---|---|---|---|---:|---:|
| 130318-122 | 37 → 62 | 1.2907 × 2.1350 × 2.7193 | 1851 / 1851 / 1847 / 1851 | 0.0056 | 0.0061 |
| 130501-311 | 40 → 65 | 2.0991 × 2.5162 × 1.2652 | 1501 / 1501 / 1497 / 1501 | 0.0051 | 0.0070 |
| 130518-711 | 38 → 63 | 1.9316 × 2.3190 × 1.8124 | 1553 / 1550 / 1546 / 1553 | 0.0047 | 0.0058 |

| Run | Lift to min Y 1.60 (m) | Left / right outward overhang at respective slots (m) | XZ grid size | No detected shell crossing at extra 0 / 50 / 100 mm |
|---|---:|---|---:|---|
| 130318-122 | 1.4356 | 0 / 0.3099 | 252 | 0 / 0 / 0 |
| 130501-311 | 1.3787 | 0.2361 / 0.5545 | 456 | 0 / 6 / 4 |
| 130518-711 | 1.4071 | 0.2072 / 0.4159 | 405 | 0 / 0 / 0 |

All 1,113 positions with the lowest point at chassis height crossed the visual shell. All three lifted left-slot poses crossed high rear faces. At actual bed height the second pose missed that high subset while still intersecting the lower truck. The center slot had no overhang, yet every pose intersected the shell there.

After running the reader with --grid for each folder, run `python -B Tools/Art/BedFit/compare.py`. This shifts the measured snapshots by a constant truck-local translation, preserving the observed turn and camp offsets. It approximates motion at a different slot and does not simulate the change in rotational lag from moving the anchor. Of the second pose's six +50 mm exceptions, five crossed at turn and all six at camp. One of four +100 mm exceptions crossed at turn and camp. The other three had no detected crossing at the four photo times, with target X −0.1823, Y 2.5787 and Z −2.4047 / −2.3551 / −2.3055. All three leave 100 mm above the solid chassis at secure. No support or continuous clearance is established.

Offline superposition of secured poses gave body intersections in all nine ordered adjacent pairs including repeated poses at both stock height and individual chassis lifts. At outer spacing 1.30 m only the first pose on the left with either other pose on the right crossed at both heights. Even when bodies miss each other, each still crosses the truck at those slots. No supported translation was found for one, two or three in this screen. Moving a slot vertically alone would leave the high rear geometry in conflict. Preserve the incoming mesh as the control for any later orientation or bed-layout comparison.

## Full-mesh diagnostic

Windows graphical development player only. Lead runs `-csdev -cs-return-haul-check -cs-bed-fit`. No independent startup. Read the completed folder using `python -B Tools/Art/BedFit/read_fit.py Builds/CrewPreview/ReturnHaulChecks/<run> --grid`. Omit --grid for snapshots alone.

Five BDF1 files per run, each at most 320,032 bytes including SHA-256 of preceding bytes. Presecure overwrites on retries and must match the final reel tick. Secured follows 25 ticks later. Turn, camp and dock reuse PhotoAt vertices. The reader checks tick and identity against motion.csv and result.json, reconstructs world root and COM, counts strictly inset box vertices, finds visible shell crossings and compares indexed displacement after COM translation and rigid root alignment. A residual can include changes in part alignment. The four photo times do not necessarily include peak driving lag. Simultaneous multiple bodies remain unmeasured.

Little-endian BDF1 header followed by int32 stage, tick, uint32 net ID, int32 mesh instance ID, BinaryWriter UTF-8 name, vertex and index counts. Column-major float32 truck and renderer world matrices, cargo root in truck space, truck-local COM. Each of 15 bodies stores name, instance ID, kinematic byte and truck-local physics and transform matrices. Two boxes store name, truck-local matrix, local center and size. Then truck-local float32 XYZ vertices, int32 triangle indices only in presecure, then digest. The writer checks identical source mesh and triangles across snapshots.
