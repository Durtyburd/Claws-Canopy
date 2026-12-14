# Compy #26 descent audit

From Tools/Ecosystem run `python -B -m unittest test_maroon test_escape_stride`. MaroonResults.txt records the pose checks. The script reads the current SouthTerrain triangle vertices and indices and the saved redwood capsule transforms. It runs ForestHabitat.CanStep and TryDescent in memory using the existing offline host harness. A separate copy raises only the maximum remaining search length to allow two longer tests. The .82 m rows match the unchanged source. The extra bearings are ±16° and ±48°. The 360-bearing sweep is diagnostic only.

| Seed | Rounded CSV feet | Slope | Feet above support | Modeled standing margin | First rejection at .82 m |
|---|---|---:|---:|---:|---|
| −1719103292 | (−26.171, 3.812, 22.195) | 46.408° | 54.59 mm | −2.57 mm | Terrain intersects lower probe |
| 180158199 | (−125.315, 1.673, 55.057) | 38.454° | 44.89 mm | +12.01 mm | No complete corridor |
| 647226642 | (−128.681, 2.493, 55.069) | 49.865° | 66.77 mm | −9.57 mm | Terrain intersects lower probe |
| 726492957 | (−133.054, 4.002, 55.060) | 63.459° | 151.38 mm | −40.38 mm | Support gap exceeds 110 mm before clearance |

These are four different animals identified as #26 in their respective nights. The flat undercut on −1539486963 is a different case. All four steep starts had zero ordinary CanStep successes over 360 horizontal bearings at both .82 and 1.45 m. The .82 m recovery also failed every sampled bearing. Longer searches cannot recover the three origins rejected before direction selection.

StandingRoom places the lower sphere centre at 1.28 × .11 + .015 = .1558 m above terrain support. On the three intersecting faces the nearest point is inside the triangle, so perpendicular separation is .1558 times normal Y. The horizontal radius is .11 m. This is an analytical overlap of the standing probe, not a confirmed PhysX contact or an assertion that the actor's actual controller has identical geometry.

## One feasible longer route

At seed 180158199 the existing +32° relative to downhill succeeds with 1.64 m total budget. It reaches walkable support after 27 ideal .05 m steps at approximately (−124.4342, .7350, 56.0801), with at least one radius of walkable surface checked beyond. Of 360 bearings, 57 passed. A 2.46 m budget passes 114, but the production search order chooses straight downhill first and needs 31 steps. It rescues no additional archived #26 origin. Increasing the default range also changes the first successful heading for earlier positive fixtures, including the +77° outcrop case.

| Trial on 180158199 | Search ray / overlap pairs | Revalidation pairs before landing |
|---|---:|---:|
| Existing .82 m, all nine fail | 122 | 0 |
| Independent 1.64 m search | 64 | 486 |
| Independent 2.46 m search | 35 | 620 |
| Existing .82 m then one 1.64 m +32° probe | 122 + 31 | 486 |

An independent nine-way search costs at most 1 + 9 × ceil(range / .05) ground probes and no more than that many overlap calls, or 154, 298 and 451 respectively. A separately revalidated pair of ±32° probes at 1.64 m adds at most 68 pairs to the existing failed search. Only +32° worked among the normal nine there. One observed direction is insufficient to favor that side generally. Keep the short pass first, preserve the 1.2 s retry throttle, and never repeat a full fan each frame. Counts are query calls, not CPU timings.

## Safety and limits

Regression controls preserve the original slope, strictly descending approach, projected drop plus skin, one-radius absolute drop limit, missing support, water, obstacle, post-step revalidation and walkable landing checks. Flat starts, added drops, a newly blocked corridor and removed support were rejected. The earlier #24, #25 and +77° poses still pass at .82 m. Ideal steps use sampled support plus skin. The test does not predict motor sliding or movement through other actors. It omits mesh rocks, non-redwood colliders, live obstacles and physics tolerances. Rounded archive positions and sampled normals need a packaged check before any change.

All four traces show a walkable terrain sample shortly before the steep pose. Three reached the same southern terrain seam near Z=54.95. One-second samples cannot establish the exact steering or collision that took them across it. For the invalid origins investigate prevention by recording requested displacement, actual motor displacement, support and capsule margin at the seam. A longer search cannot correct an invalid starting probe. For the single valid origin, replay the original .82 m failure and a bounded second pass under the actual motor before considering integration. Do not bypass the origin gate or relax any drop or clearance check.
