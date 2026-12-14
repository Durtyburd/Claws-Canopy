# Small cargo unload check

Use a fresh graphical Windows development player with `-csdev -cs-unload-check` alone. The check owns a slotless local host with listening disabled. It closes that host and requests terminal exit after success or failure. Allow more than the internal 240 s wall timeout. Output goes beside the executable under `UnloadChecks`. Check result.txt for completion, then run `python -B Tools/Art/Unload/verify.py "<timestamp folder>"`.

PASS grades capture only. Review each control, accepted flag, claim and revision, penetration and post-release motion separately. A rejected operation remains in the evidence. There are six fresh deaths in a fixed order, Raptor then Compy, each on flat, wall and ledge. No bed stacking, driver input, client replication or save path is exercised.

## CrewPreview 20261214-112622-280-UTC

The verifier checked 1,092 snapshots across six fresh deaths. All six unloads returned true and reported `Cargo released`, including both wall and ledge cases. Each operation advanced the revision once, emptied the bed, cleared the winch claim and returned all 15 bodies to dynamic simulation. Those states held through tick 150. No denial was observed. Five cases satisfied their strict geometry checks. The Raptor ledge provided partial support and is unsuitable as a fully unsupported control.

The truck parked at (0, 250, 0) with the wheel bottoms on the deck. All six deaths occurred at normalized idle phase 0.0600. All 15 bodies slept before pickup. The largest bed slot error was below 0.001 mm. The unload root target was (3.5, 250.5, −1) in every case. The largest immediate body position difference from the projected pose was under 0.032 mm.

| Case | Sleep tick | Revision | Projected rays deck / wall / catch | Max penetration at release (mm) | Peak speed (m/s), part and tick | Torso COM change Y at 3 s (m) |
|---|---:|---|---|---:|---|---:|
| Raptor flat | 318 | 4 → 5 | 45 / 0 / 0 | 0 | 0.807 Head_M at 4 | −0.0469 |
| Raptor wall | 378 | 8 → 9 | 39 / 6 / 0 | 371.27 | 10.290 Ankle_R at 17 | +0.0193 |
| Raptor ledge, partial | 266 | 12 → 13 | 7 / 0 / 38 | 0 | 12.541 Neck1_M at 57 | −3.0253 |
| Compy flat | 129 | 16 → 17 | 45 / 0 / 0 | 0 | 2.506 Tail3_M at 13 | −0.3416 |
| Compy wall | 133 | 20 → 21 | 14 / 31 / 0 | 276.09 | 5.070 Tail3_M at 3 | −0.3424 |
| Compy ledge | 115 | 24 → 25 | 0 / 0 / 45 | 0 | 7.861 torso at 41 | −3.3327 |

**Flat ground.** Both releases began clear of solids. During settling, peak deck penetration reached 1.03 mm on Raptor Tail5_M at tick 22 and 10.40 mm on the Compy torso at tick 13.

**Wall.** Both torsos began inside the obstacle. Raptor Ankle_R reached 272.22 mm penetration at tick 107. At tick 150 both hips, knees, ankles and two spine shapes still penetrated the wall, deepest at Hip_L (245.66 mm). Compy Spine2_M reached 239.93 mm at tick 1. No Compy wall penetration remained at tick 150.

**Ledge.** Seven Raptor head and neck samples lay above the deck with gaps of 26.7–32.6 mm. All three torso samples saw only the catch floor 3.027–3.213 m below. The body fell under the edge, with Tail5_M reaching 166.41 mm catch penetration at tick 45. After falling below the deck, rays from above can hit the overhead deck. The final 18 catch rays do not establish regained deck support. Compy had all 45 rays over the catch floor at projection and at tick 150. Its torso reached 8.89 mm catch penetration at tick 41.

## Setup

* Four wheel proxies and two chassis boxes were observed in the earlier TruckExit check. The fixture remeasures the lowest wheel and box surfaces, parks the real kinematic truck at wheel support on Y 250, and checks the chassis and ledge clearance. A second solid floor at Y 247 catches drops.
* Each idle death uses TakeDamage and must reach sleep on all 15 bodies within 900 fixed steps. A single coherent pickup placement puts the torso 2.4 m behind the winch. The actual player supplies the attachment transform. TryAttach and TrySecure precede 25 bed ticks. The server calls TryOperate with Unload and the observed revision. This bypasses the player command and input validation. No release corrections are applied. The fixture records 150 more 20 ms steps even on denial.
* The projected pose translates every bed shape by the difference between the original unload root target (truck local 3.5, .5, −1) and actual root. The torso COM can differ substantially. A temporary solid wall is centered horizontally on projected COM. The ledge case moves the deck edge to X 2.0 while preserving truck support.
* The verifier reports strict control checks. Flat requires all 45 projected rays on the deck with no positive penetration, wall requires actual projected wall penetration, and ledge requires all 45 rays over the catch floor. A false control calls for examining the individual samples before interpreting the result. These are diagnostic labels only.

## Evidence

Each complete run has 1,092 state rows, 16,380 body rows and 49,140 support samples. The key is trial, phase and phase-local tick. Sleep tick gives the fall duration. Before, projected and immediate are sampled without advancing physics. Projected positions are hypothetical and retain the bed state flags.

* setup.txt contains support measurements, death phase, sleep count, slot error and candidate geometry.
* states.csv records cargo network ID, winch revision and bed count, hook presence, winch claim, attachment, secured and kinematic flags, return value, status, root position and torso COM.
* limbs.csv records world body pose, velocity, angular velocity, freeze and sleep flags, collider radius and both world capsule endpoints. Sphere endpoints coincide.
* overlaps.csv contains one row per external solid shape returned by a sphere or capsule query. Ignored collision pairs are retained. The ignore flag reflects the sampled state, including bed collision suppression during projection. ComputePenetration supplies depth in metres and separation direction when available. Self and triggers are excluded.
* support.csv samples each endpoint and midpoint vertically from above the fixture. Gap is the sample height minus radius minus the highest external surface height. A wall top above a limb yields a negative gap. Check the object name and separate penetration data before interpreting support. Rays describe geometry, not contact forces. The catch floor is not support at deck height.

The check covers one fall per case. Fresh deaths can differ in pose. Collider measurements cannot establish visible skin clearance.
