# Forest perimeter trial, 14 December 2026 UTC

**The temporary band stopped a walking player and a driven truck on the flat south approach. Both retreated under normal movement input.** This supports further testing. Other edges, cargo recovery and safe dismounts remain unverified in motion.

## Reproduce from the project root

The first command reads the original offline survey. The other commands compare archived CrewPreview captures. The short pair should return a nonzero exit code because neither truck reached the boundary.

```powershell
$preview = 'Builds/CrewPreview'
$trials = "$preview/ForestEdgeTrials"
python -B Tools/Ecosystem/forest_edge.py "$preview/ForestEdgeChecks/20261214-110858-525-UTC"
python -B Tools/Ecosystem/forest_edge_trial.py "$trials/20261214-111721-529-UTC-open" "$trials/20261214-111727-655-UTC-band"
python -B Tools/Ecosystem/forest_edge_trial.py "$trials/20261214-111909-968-UTC-open" "$trials/20261214-111916-272-UTC-band"
```

For a new Windows development forest preview containing the fixture, the lead can run these commands serially. Use the new timestamped directories in the comparator. The current fixture uses the longer truck limits.

```powershell
$exe = (Resolve-Path 'Builds/CrewPreview/ClawCanopyPrototype.exe').Path
Start-Process -FilePath $exe -ArgumentList '-csdev','-cs-forest-edge-check' -WindowStyle Hidden -Wait
Start-Process -FilePath $exe -ArgumentList '-csdev','-cs-forest-edge-open' -WindowStyle Hidden -Wait
Start-Process -FilePath $exe -ArgumentList '-csdev','-cs-forest-edge-band' -WindowStyle Hidden -Wait
```

The passive survey runs offline. Each motion process starts a fresh solo host with closed slots, listening disabled, AI updates disabled and 20 ms physics steps. A PASS in result.txt means capture complete. Use the paired verifier to assess movement. All four captures completed and all twelve before/active/restored surveys passed structural validation. The band arm creates four temporary static boxes extending 4 m outward from X ±150 and Z −32/170, Y −20 to +20, with overlapping corners. The fixture removes them in cleanup. Restored probes found no trial wall. The truck can occupy a restored cast.

## Measured south motion

X 0, starting Z −25, terrain Y −0.05. The signed gap measures the leading controller or chassis face relative to Z −32. Negative indicates that the face crossed the cutoff. The open arm brakes at that crossing. All roots kept ground support, so the test never drove a whole actor off the map.

| Final arm | Approach ticks | Minimum gap (m) | Ticks with wall contact | Retreat (m) |
|---|---:|---:|---:|---:|
| 111909-968 open foot | 84 | −0.0200 | 0 | 5.760 |
| 111916-272 band foot | 102 | +0.0800 | 20 | 5.680 |
| 111909-968 open truck | 428 | −0.01655 | 0 | 3.420 |
| 111916-272 band truck | 447 | −0.000004 | 55 | 3.409 |

The guarded truck contacted the wall during 20 approach ticks, 24 brake ticks and the first 11 retreat ticks. The last retreat sample was clear. The guarded player contacted only during the 20 approach ticks. The horizontal box and capsule sweeps measured 4.39375 and 6.70000 m free in the band arm, 14 m each when open.

**Initial pair 111721-529 / 111727-655.** Both foot outcomes repeated in the final pair. Both trucks exhausted the 235-tick approach while grounded and still moving at 0.54545 m/s. They travelled 2.29597 m before braking and stopped 2.08909 m short without wall contact. The measured motion agrees with 0.16 throttle, 7 m/s² acceleration, forest resistance 1.65 and linear damping 0.4. Only truck time budgets increased to 550 approach and 500 retreat ticks with a larger overall limit. The contact, braking and retreat checks stayed in place.

## River, trees and coverage limits

- All six passive outer lanes had support at the cutoff and none 0.25 m outside. North terrain obstructed the level capsule sweep. Both river-side and both dry-side box sweeps began overlapped. A level sweep cannot establish a drivable grade.
- Both bridge centers retained deck heights 0.1432 and 0.1452 m and 14 m clear sweeps. The river center at X 43, Z 70 retained bed Y −2.75 under water Y −0.62. The river capsule swept 14 m. The box began overlapping **both runtime bank meshes** in both arms. No submerged vehicle escape was demonstrated.
- At X ±147, Z 69/70/71, 24 lateral rays hit the band 3 m out at Y −19.9, −2.85, −2.65 and −0.62. Six passed below at −20.1. All 30 missed trial walls in the open arm. Both side volumes intersected the bed, both banks and both shaped terrain meshes at the seams. Test trapping and retrieval along those joins before adoption.
- Both side surveys found two east redwood capsules in the proposed volume, 079 at X/Z 148.845/120.756 and 026 at 148.074/−2.637. These are static overlaps. No live animal, limb, cable or truck squeeze test was run there. North/south tree intersections were outside this side-only inventory. Wildlife pursuit, perception and moving obstructions remain untested.

## Projected placement hazards

Each arm sampled 45 horizontal virtual truck poses across the south midpoint and two southern corners, with three anchor points each. The 0.25 m thin-wall comparison uses signed point distances only. No thin collider was installed. Corner probes use local support height and a level chassis. They do not prove the truck fits on that slope.

- At the raw exit anchor the legacy capsule was clear despite missing or uneven support in 4/15 south and 14/30 corner cases when open, 0/15 and 2/30 with the band. The support screen includes eight ring samples. The standing capsule overlapped the band in 4 south and 12 corner cases. These flag possible forced placement hazards.
- The small-load destination at local (+3.5,+0.5,−1) lay more than 0.25 m outside in 3 south and 9 corner cases. The 0.5 m proxy sphere touched the band in 5 south and 15 corner cases. Direct placement could embed cargo or cause ejection. No physical unload, articulated pose, forced exit or ejection was exercised.
- **These are legacy projections.** The fixture measures raw ExitPoint, winch and unload offsets. In d2912ff, PrototypePlayer.LeaveTruck checks PrototypeTruck.TryDriverExit for a living normal exit. It rotates the anchor by horizontal yaw, measures from the lowest active body collider, casts down 2.5 m from bottom +1.25 m, rejects unsuitable support and checks a full standing capsule at floor +0.10 m. Forced exit bypasses this check. Neither legacyOverlap nor standingOverlap at the raw anchor evaluates the new call. A separate live exit test is needed to establish acceptance.

## Source audit

Compared against d2912ffe003682f80b4d673588453ad804a41774. Commit 6ba312a added the four files missing from that revision, namely Assets/Scripts/Prototype/ForestEdgeCheck.cs and its .meta, Tools/Ecosystem/forest_edge.py and forest_edge_trial.py. The trial verifier imports the passive verifier. The following dependencies were tracked and matched the working sources at review.

- SaveCheck.cs supplies SaveCheckClosed. TreeHideCheck.cs supplies TreeStage. TruckExitCheck.cs supplies StageExitDriver and ExitCheckAttached.
- PrototypePlayer.Development.cs supplies SetFixtureMovement. PrototypePlayer.cs supplies the private eight-argument ReceiveMovement bound by reflection. PrototypeSessionManager, delivery bay, ForestRiverBanks, PrototypeTruck, ForestDrivingSurface and PrototypeWinch are tracked. The forest scene and terrain assets matched.
- Local changes to GaitCheck.cs, RexBridgeHaulCheck.cs and WildlifeCheck.cs supply no required edge hooks. The working Player prefab hierarchy differs, but its CharacterController block matches. Target prefabs also differ in serialized turn lag or network asset IDs. The archive does not establish executable identity with a clean checkout. This is a source and trace review only.
