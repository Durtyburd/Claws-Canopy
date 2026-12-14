# Rex envelope trial audit

**Reject this fit for gameplay.** Three crossings completed and failed the 5 cm skin depth gate. West-north stalled. Its added left ankle hull entered above the deck, then straddled the surface well inside the deck footprint and eventually lay entirely beneath it. Separately, its added tail supports repeatedly intersected the negative-X rail. The logs do not identify the force that stopped the load.

## Scope and provenance

Reviewed the four December 14, 2026 UTC runs in `Builds/CrewPreview/RexEnvelopeChecks` from 05:17:03 to 05:17:32. Inputs per direction were `result.txt`, `tow.csv`, `deckPair.txt`, `envelope.json` and `towPose.bin`. All distances below are metres and step numbers are zero-based. The CSV records 50 Hz samples. Binary samples occur every ten steps plus the last off-grid step for completed crossings. West-north has an incomplete footer (−2), 1,066 measured ticks and 107 complete grid records through step 1060. Only that prefix was inspected in memory. The normal reader still rejects incomplete crossings.

Each run registered 15 unshrunk convex inputs on the cargo root and 14 articulated bodies. Reports list 105 original self pairs checked, 315 new self ignores and 90 truck ignores, with zero reported COM, inertia and inertia-rotation deltas. Initial terrain overlaps were absent in both northbound runs. East-south began with Knee_L 0.954 and Ankle_R 0.314 below the northern terrain by the initial penetration query. West-south began with Knee_L 0.656 against terrain, Knee_L 0.229 and Hip_R 0.126 against the north haul road. These are penetration distances along the separating direction, not necessarily vertical.

## Rail evidence

`RexRailObserver.OnCollisionEnter` counts truck and cargo hierarchies. No callback records a collider ID, impulse or normal. No truck entries were recorded. The per-step overlap query counts penetrating hulls after simulation. Contact entries can occur without a remaining overlap.

For each saved pose, transformed each sidecar input hull by its recorded owner source matrix and tested it against both rail boxes using box normals, hull face normals and edge cross axes. Tested authored sphere/capsule axis segments against the same boxes using nearest distance and radius. The reconstructed number of intersections matched `penetrating_hulls` on **370 of 370** sampled poses. This supports the following owner estimates for geometric overlaps. The cooked PhysX faces and per-event contact owners were not captured.

| Run | Load entries | 50 Hz skin / hull overlap frames | Saved poses with hull overlap | Added hull intersections | Authored hull intersections |
|---|---:|---:|---:|---|---|
| East north | 1 | 1 / 0 | 0 of 86 | None | None |
| East south | 13 | 90 / 142 | 13 of 88 | +X Tail3_M ×6, Tail5_M ×6 | +X Tail5_M ×1 at step 520 |
| West north | 32 | 9 / 450 | 43 of 107 | −X Tail3_M ×10, Tail5_M ×41 | None |
| West south | 3 | 36 / 7 | 1 of 89 | +X Tail1_M at step 310 | None |

More than one hull can overlap in one pose. East-north's single entry at step 789 has no identified shape. In west-north the first load entry occurred at 315. The first sampled negative-X tail overlap was at 330. Their timing does not prove a connection to the ankle descent.

## West-north deck and approach

Verified against the saved `LoggingForestBlockout.unity`, the actual vertex/index buffers in `Assets/Art/ForestEnvironment/RoadMeshes/Road_2.asset`, and the fixture's deck reference. The direction of travel is +Z.

* The enabled, non-trigger `West bridge` BoxCollider (1820430022) is centered at (0, 0.04, 70) with world size (13, 0.18, 21). Its solid footprint spans X −6.5 to +6.5 and Z 59.5 to 80.5, from Y −0.050 to +0.130.
* The enabled, non-trigger, nonconvex `Dirt route - West bridge` MeshCollider (103098701) references Road_2. Its flat top is Y 0.1432, 13.2 mm above the box. The road is an upward-facing surface with 40 vertices and 56 triangles. Five X columns at −8, −6.5, 0, 6.5, 8 and eight Z rows from 59.5 through 80.5 at 3 m spacing form 28 flat triangles covering 273 m², plus 28 shoulder triangles descending to Y −0.035. There are no bottom or end faces on the mesh. The box is separate. The asset shows no missing flat cell. The camp approach Road_1 ends at Z 60 with top Y 0.1128, overlapping the start by 0.5 m.
* Both bridge colliders are on layer 0 (Default) with no include/exclude overrides. The source TRex prefab's Ankle_L is on layer 0, with no layer override in TRexTarget. The envelope child copies the original support layer. The project collision matrix enables Default against Default. The inspected fixture filters new self collisions and the winch filters truck collisions. No bridge exclusion was found. These are serialized settings and code paths, not a live collision-pair trace. The road renderer being disabled does not disable its collider.

## First observed loss of left ankle support

Bounds below use the transformed **input convex vertices** of `Envelope_Ankle_L` (slot 3). Capsule bottom is the lower endpoint Y minus world radius of the original Ankle_L support. Neither is inferred from the rendered foot.

| Step | Seconds | Added hull Z span | Added min Y | Added max Y | Authored capsule bottom Y |
|---:|---:|---|---:|---:|---:|
| 250 | 5.0 | 58.721–59.231 | 2.698 | 4.005 | 1.559 |
| 260 | 5.2 | 59.539–60.349 | 3.174 | 4.469 | 2.049 |
| 270 | 5.4 | 59.154–59.952 | 4.204 | 5.701 | 3.621 |
| 290 | 5.8 | 61.830–62.625 | 3.623 | 4.976 | 3.385 |
| 320 | 6.4 | 62.904–64.506 | 0.511 | 1.001 | 0.143 |
| 330 | 6.6 | 63.055–64.659 | 0.099 | 0.625 | 0.136 |
| 350 | 7.0 | 63.600–65.194 | 0.130 | 0.658 | 0.163 |
| 360 | 7.2 | 63.749–65.349 | 0.102 | 0.639 | 0.140 |
| 370 | 7.4 | 63.935–65.466 | −0.387 | 0.447 | 0.140 |
| 440 | 8.8 | 64.891–66.176 | −1.270 | 0.146 | 0.219 |
| 450 | 9.0 | 65.210–66.446 | −1.387 | 0.089 | 0.173 |
| 510 | 10.2 | 67.478–68.368 | −1.608 | 0.065 | 0.151 |
| 1060 | 21.2 | 72.963–73.689 | −1.626 | 0.094 | 0.038 |

The first exported entry over the deck was high above it at 260. The hull briefly straddled the start in Z at 270–280 while still elevated. At 320 it was entirely above the flat surface. At 330 its lowest point was (−4.1744, 0.0991, 64.6592), about 44 mm below the mesh and 31 mm below the box top. The whole hull then lay inside the footprint in XZ. At 370 its lowest point was below the underside of the box, with its top still above the road. The location near the Z 65.5 triangle row does not establish a seam defect. At 450 the whole input hull was below the flat top, and remained below at all 62 exported poses through 1060.

The evidence supports **descent through the interior surface** rather than first entering underneath from the approach. The first sampled penetration is bracketed by 320–330, deeper descent through the box underside by 360–370, and full submergence below the mesh by 440–450. The exact intervening physics ticks, cooked hull, contact response and continuous path are unknown. The earlier global skin depth above 5 cm at step 239 involves other geometry. That value cannot date ankle support loss.

## Peak deck mismatch

The peak data come from the original 50 Hz paired samples. Source depth uses the **same vertex** with original skin weights and physical source matrices. Negative depth is above deck. Added depth is baked minus source. The closest live hull distance includes the convex additions. The signed analytic distances in deckPair.txt cover the original primitives only.

| Direction | Step / vertex | Baked depth | Source depth | Added depth | Nearest live hull / gap | Original gap | Maximum pivot separation |
|---|---|---:|---:|---:|---|---:|---:|
| East north | 268 / 3964 | 0.898 | −0.055 | +0.953 | Head_M / 1.249 | 1.249 | 1.256 |
| East south | 503 / 3004 | 0.822 | 0.212 | +0.610 | Envelope_Ankle_L / 0.868 | 1.647 | 0.345 |
| West north | 509 / 3004 | 1.309 | 1.456 | −0.147 | Envelope_Ankle_L / 0.470 | 1.891 | 0.565 |
| West south | 496 / 4156 | 1.013 | 0.190 | +0.824 | Envelope_Head_M / 1.009 | 1.811 | 0.475 |

At west-north step 509 the original ankle capsule bottom was 0.095 above the deck. The nearest exported pose at 510 has the added ankle hull top 0.078 below the deck and the original capsule bottom 0.151 above. The 509 rail query counted two hulls. At 510 the geometric matches were the added Tail3_M and Tail5_M. The peak deck failure is spatially distinct from the rail overlaps.

## West-north stall

The run stopped at step 1065 (21.30 s), after six seconds without the required 0.15 m progress increment. In the final 300 CSV rows (766–1065), 295 had penetrating hulls, with 242 single and 53 double overlaps. Zero counts occurred at 780, 781, 789, 790 and 793. Load entry counts increased at 790, 819 and 852. Step 790 demonstrates that a contact entry and a post-solver intersection are different observations.

At the final 30 saved poses, Tail5_M intersected the negative-X rail 28 times and Tail3_M six times, all on new shapes. No original primitive intersection was reconstructed. The rail spans X −6.495 to −6.185, Y 0.1332–1.2532 and Z 59.65–80.35. At 1060 the new tail tip input hull spans X −7.931 to −5.998 with approximately 0.8 mm separating-axis overlap. Very small overlaps are sensitive to cooking and rounding.

All 300 rows identified vertex 3004 as deepest. In the final 30 poses its baked depth was 0.951–1.026, and physical-source depth 1.066–1.101. Copy motion reduced depth by 0.043–0.136. Its distance to the added ankle hull was 0.381–0.436, versus 1.668–1.682 to the nearest original primitive. The original ankle capsule bottom was 0.038–0.061 above deck while the added ankle top was 0.049–0.084 beneath it. At 1060 the largest pivot separation was 0.412 at Tail5_M.

Truck minus cargo progress ranged from 13.349 to 13.807 in those final rows. At 1065 truck speed was 0.001 m/s and the fixture's lag-dependent target was approximately 0.19 m/s. No per-body impulse, tire force or contact manifold was logged. The observed tail intersections, ankle descent and reduced drive target cannot establish which mechanism caused the stall.
