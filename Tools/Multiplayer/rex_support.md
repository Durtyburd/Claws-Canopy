# Rex bridge support study

**Do not ship the tested compound.** Across four held-out crossings it missed the 5 cm depth target on all 197 sampled poses that already exceeded it. On west-south it intersected a rail box in eight poses. Even the fit using all 342 poses retained 2.303 m of uncovered depth. This study screens geometry on recorded poses. It cannot predict the next physics solution, load stability, friction, collision filtering, or actual hover.

## Reproduce

From the Unity project root, with Python 3.10 and NumPy 1.26.4

```powershell
py -3.10 -B Tools/Multiplayer/rex_support.py Builds/CrewPreview/RexTowPoseChecks/baseline --details
py -3.10 -B Tools/Multiplayer/test_rex_support.py -v
```

The reader accepts four distinct TOWPOSE1 baseline directions. Detailed JSON includes the fitted shapes as [source body name, source-local center XYZ, world radius in metres]. Existing supports remain present. The checks cover pitched, vertical and zero-length capsules, rail corners, different-body filtering and all training bounds for each fold. The training test skips if the four captures are missing.

The input runs are the Dec 14, 2026 UTC baseline captures from 04:58:47 through 04:59:16. East-north, east-south, west-north, west-south have 838, 847, 875, 803 original ticks and 85, 86, 89, 82 poses respectively. These directions share the same asset. Four trajectories cannot establish generalization to other loads, terrain or starting poses. 5 Hz sampling plus the last frame misses some 50 Hz peaks.

## Method

Each of the 4,322 vertices is assigned to the body with greatest skin weight at handoff. Limb regions combine hip, knee and ankle by side. Trunk combines the cargo root and spine. These are weight labels, so a vertex near a joint can move relative to its assigned support. No manual anatomy labels or mesh area weighting were used.

* **Base** uses the recorded 15 support capsules and spheres.
* **Head** reconstructs the four extra forward spheres using the existing head-fit rule on each baseline rest mesh and physical head bind. Bands have nominal length 0.5 m. Three radii cap at 1.05 m and the last measures about 0.856 m. The separate historical runs measured about 0.846 m for the last sphere.
* **Compact and broad** use each run's own death bind only. For each of 15 links, initialize at the cluster mean and add farthest points until within 0.90 m or four seeds. Use up to 12 Lloyd iterations. Each center becomes a body-fixed sphere. Compact uses the 90th percentile vertex radius plus 0.025 m, clipped to 0.12–0.80 m. Broad uses the 98th percentile plus 0.025 m, clipped to 0.12–1.05 m.
* **Trimmed** uses one fixed compact fit from the first training direction in alphabetical order. Shrink radii across the training poses for 0.05 m rail clearance, at most 0.05 m extra low-point depth, and zero added different-body overlap. Limit the spheres against the forbidden prism below the lowest on-deck vertex, or the deck plane when none lie over it. Retain larger feasible spheres first and shrink subsequent ones against them. Drop radii below 0.12 m. No same-body exclusion zone. This greedy screen is one feasible construction, with no optimality claim.
* **Held** repeats this trim on three directions and applies the frozen local centers and radii to the fourth. No test poses, test rest mesh, or test-specific retuning enter the fit. Only scoring uses the test mesh. All 1,026 training pose evaluations passed the three constraints across four folds.

At each below-deck vertex inside the flat deck footprint, solve the lowest point of the union of sphere/capsule solids on its vertical line. No XZ intersection leaves its entire measured depth uncovered. For a finite lower envelope above the vertex, residual is the lesser of actual depth and the vertical shortfall. Reached means the envelope extends at least as far down as the vertex. This is a directional envelope test, not a volume inclusion test. Counts pool repeated vertex observations and weight them equally.

## Same-pose screen

216 of 342 poses have vertices over the flat deck. 197 have penetration. Across these there are 213,823 below-deck vertex observations. All lengths are metres.

| Fit | Added | No XZ | Too shallow | Reached | Residual >5 cm | Worst residual | Poses >5 cm |
|---|---:|---:|---:|---:|---:|---:|---:|
| Base | 0 | 193368 | 20455 | 0 | 205669 | 2.325 | 197 |
| Head | 4 | 94236 | 32028 | 87559 | 118602 | 2.273 | 195 |
| Compact | 56 | 18456 | 42984 | 152383 | 56953 | 2.303 | 188 |
| Broad | 56 | 4900 | 26601 | 182322 | 29010 | 2.273 | 185 |
| Trimmed, all poses | 35 | 62129 | 97642 | 54052 | 149688 | 2.303 | 197 |
| Held, four folds | 33–36 | 65314 | 94615 | 53894 | 150247 | 2.303 | 197 |

**Overshoot** is the maximum distance by which the added spheres' lowest point over the flat footprint extends below the lowest skin vertex over that footprint, evaluated only where both exist. This global proxy may miss local gaps. Head was comparable in 177 poses, compact and broad in 216, trimmed and held in 206. With no skin in the footprint, added shapes dipped below the deck in 2 head, 3 compact and 4 broad poses. None did so for either trimmed set.

**Rail gap** is the minimum point-to-rail-AABB distance from an added sphere center minus its radius. Negative means intersection. The original hulls are unchanged. West-south already had one load hit, 130 skin frames and 17 hull penetration frames at 50 Hz. The other three baseline reports show zero. All eight held-out added-sphere intersections (steps 520 through 590 by tens) coincide with existing skin overlap. Only step 550 also had an existing hull penetration. Seven poses thus gain a solid intersection where the recorded original hulls had none. A positive gap for added shapes cannot clear an existing intersection.

**Overlap** uses shortest distance between support axes minus both radii. Penetration above 1 µm counts. The original hulls already had 3,367 different-body shape-pair observations across 16 body pairs. Added counts exclude these original shape-shape comparisons and ignore shapes sharing one rigidbody. New body-pair observations additionally exclude body pairs already overlapping in that same pose. These are potential geometric overlaps, regardless of ignored collisions.

| Fit | Rail gap | Rail frames | Overshoot | Overshoot >5 cm frames | Added shape overlaps | New body-pair observations | Max added overlap |
|---|---:|---:|---:|---:|---:|---:|---:|
| Head | +0.472 | 0 | 2.889 | 141 | 1 | 1 | 0.040 |
| Compact | −0.531 | 13 | 1.635 | 179 | 21723 | 6739 | 1.214 |
| Broad | −0.574 | 18 | 2.635 | 188 | 45264 | 9207 | 1.690 |
| Trimmed | +0.073 | 0 | 0.050 | 0 | 0 | 0 | 0 |
| Held | −0.134 | 8 | 0.479 | 17 | 192 | 174 | 0.389 |

## Held-out breakdown

| Test | Added | No XZ | Shallow | Reached | Max no XZ | Max shallow | Rail gap | Overshoot | Added overlaps | New body-pair observations |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| East north | 34 | 12813 | 22273 | 16180 | 1.779 | 1.510 | +0.306 | 0.091 | 42 | 42 |
| East south | 33 | 14185 | 23483 | 11255 | 2.077 | 1.753 | +1.567 | 0.479 | 6 | 2 |
| West north | 34 | 22970 | 23067 | 13707 | 2.303 | 1.752 | +1.562 | 0.477 | 142 | 129 |
| West south | 36 | 15346 | 25792 | 12752 | 1.949 | 1.532 | −0.134 | 0.037 | 2 | 1 |

Added different-body overlaps occur in 117 held-out poses. 111 poses introduce body pairs absent in their original pose. West-north accounts for 142 of the 192 added overlaps. Only west-south intersects rails.

| Weight region | Total | Held no XZ | Held shallow | Held max no XZ | Held max shallow | Held >5 cm | Head-only >5 cm | Compact >5 cm | Broad >5 cm |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Head | 127599 | 43636 | 56617 | 2.303 | 1.753 | 96705 | 40191 | 46481 | 24684 |
| Neck | 25236 | 9635 | 8233 | 1.383 | 1.268 | 16435 | 21254 | 3607 | 754 |
| Trunk | 13900 | 3588 | 6150 | 0.566 | 0.842 | 7709 | 12420 | 1229 | 42 |
| Left leg | 44314 | 6669 | 23033 | 1.197 | 1.210 | 27670 | 42594 | 4620 | 3011 |
| Right leg | 101 | 22 | 79 | 0.048 | 0.120 | 22 | 22 | 21 | 20 |
| Tail | 2673 | 1764 | 503 | 0.745 | 0.461 | 1706 | 2121 | 995 | 499 |

## Historical independent runs

The separate RexHeadFitChecks peak reports recorded 50 Hz deck depths of 1.690, 2.441, 1.678 and 2.427 m in east-north, east-south, west-north and west-south. Nearest hulls were Knee_L, Ankle_R, Knee_L and Hip_L respectively. Those were different simulated crossings. The same-pose head experiment above leaves the recorded baseline motion unchanged.

The broad fit covers the most vertex observations but adds intersections, while trimming loses much of the head coverage. Before another physics trial, inspect why the head-weighted rest surface projects so far beyond the physical head and why the copied pose moves relative to the physical links. Independent checks of the left leg and neck remain necessary.
