# Forest haul coverage, 14 December 2026

**A packaged Raptor completed the Return road turn, drove clear of the pad and earned one $90 payment.** The corresponding dynamic T. rex return remains open. Skin clipping remains visible in the small-load trial.

## Evidence by segment

| Segment | Small bed cargo | Large dynamic tow |
|---|---|---|
| Pickup and handling | CrewPreview guest hook 6dcb86a8 shows loose, hooked and released Raptor on a shared test deck. Capacity checks include securing and unloading with paused physics. | The bridge fixture attaches, reels and secures a full-size 12 m T. rex before driving. |
| Real forest bridges | Editor Raptor loop crosses west northbound, then east southbound. No small-load packaged crossing trace located. | Packaged straight approaches and departures exist in all four directions. Deck clipping and intermittent west-north stalls remain open below. |
| North grades and connecting turns | Editor route includes North haul road, North loop crossroad, North bridge approach, the east elbow and the return to camp. No matching packaged cargo trace located. | No full ridge ascent, descent, connected turn or return-to-pad trace located. |
| Return junction and pad | Packaged Raptor pickup, powered return, release, driven clearance, launch and duplicate checks passed in one solo run. | No packaged delivery of a large body from a driven tow located. A successful crossing alone says nothing about getting its root onto the pad. |

The two sizes need separate evidence. PrototypeWinch.FixedUpdate places secured small cargo in bed slots. Large cargo stays dynamic and is pulled toward a point behind the truck, 9.5 m for the 12 m Rex. Release moves a small body to local (+3.5, +0.5, −1). A released large body stays where it came to rest. Check actual cargo root, articulation and ownership through the entire motion.

## Packaged Raptor return, 12:52:28 UTC

Recheck the existing capture from the project root with `python -B Tools/Ecosystem/return_haul.py Builds/CrewPreview/ReturnHaulChecks/20261214-125228-117-UTC`. The verifier passed. I also checked motion.csv, result.json and all seven PNGs. The 1,405 consecutive 20 ms records retain net ID 4 and cargo ID `63f54c6e5b1b494c89cf8d8299d3d842` until launch.

- **Pickup and route.** Hook reach was 2.024 m with clear actor and cable paths. Reeling shortened the cable from 4.986 to 3.447 m over 38 ticks, crossing the 3.5 m secure threshold. After 25 stationary bed ticks the truck drove 60.23 m in 1,073 ticks through both bends. Peak loaded speed was 3.012 m/s. All samples reported truck ground support. It stopped at XZ (11.740, 3.448), yaw 85.29°. No fixture repositioning followed attachment.
- **Release and clearance.** Production unload relocates the entire rig beside the truck. The released root matched its target within 0.00001 m at (11.030, 0.650, −0.122). All 15 bodies were dynamic again for 50 release ticks and 218 clearance ticks. The root moved 0.559 m from release to (10.514, 0.441, −0.081) and stayed within 1.8 mm of that final point for the last 50 samples. The truck drove clear to XZ (20.707, 3.503). The bay overlap check passed.
- **Payment.** Cash stayed at $100 and quota credit at 0 through clearance. Launch destroyed the specimen and raised balances to $190 and 90. No contract matched, so the 25% bonus path remains untested. The second bay request after 4.052 real seconds and 4.103 network seconds found an empty pad and left the launch timestamp unchanged. The ledger rejected the original ID. Both balances remained unchanged through both repeats.
- **Scope.** One solo, slotless, listener-disabled active night with other animal decisions paused. The observer stayed at pickup. Server calls bypassed subsequent operator proximity, cab entry, mapped input, switch targeting and remote replication. This covers the return leg only.

### Torso center of mass relative to the bed

Distances in metres from the recorded torso COM to the current truck slot (−0.65, 1.10, −1.25). P95 uses nearest rank.

| Phase | Ticks | Median | P95 | Peak |
|---|---:|---:|---:|---:|
| Stationary secured | 25 | <0.000001 | <0.000001 | <0.000001 |
| Return straight | 174 | 0.05945 | 0.06023 | 0.06024 |
| Return bend | 272 | 0.05684 | 0.05866 | 0.05881 |
| Camp road south | 300 | 0.05984 | 0.06104 | 0.06279 |
| Pad approach bend | 225 | 0.05587 | 0.05810 | 0.05855 |
| Dock approach and braking | 102 | 0.04511 | 0.05880 | 0.05894 |

The peak occurred on Camp road at tick 619, XZ (−0.029, 23.769), speed 2.965 m/s. The gap fell to 0.000081 m at the stop. For all 1,072 adjacent loaded driving pairs, the absolute difference between slotGap at tick t and the distance from COM(t) to COM(t+1) was under 0.000005 m. This is consistent with PrototypeWinch.FixedUpdate targeting the pre-step slot via MovePosition while the truck advances. The evidence supports a one-step offset with no accumulating slip. After release the slot distance increases to 9.432 m as the truck leaves. Only secured phases measure bed retention.

### Skin and physics caveats

ReturnHaulCheck.PhotoAt sampled every fourth baked vertex (1,247 of 4,988). Every sample had a static surface hit. Heights and depths are metres. The release photo follows one simulated second of settling.

| Photo / tick | Floor at root | Lowest sampled Y | Below surface | Maximum depth | In or touching truck boxes |
|---|---:|---:|---:|---:|---:|
| pickup 1 | 0.1156 | −0.3625 | 117 | 0.4781 | 0 |
| secured 64 | 0.1156 | 0.3558 | 0 | 0 | 474 |
| turn 369 | 0.1156 | 0.3558 | 0 | 0 | 474 |
| camp 863 | 0.1128 | 0.3530 | 0 | 0 | 474 |
| dock 1137 | 0.1500 | 0.3902 | 0 | 0 | 474 |
| release 1187 | 0.1500 | −0.0134 | 95 | 0.1634 | 0 |
| pad 1405 | 0.1500 | 0.0115 | 112 | 0.1385 | 0 |

**Visual fit remains unresolved.** Pickup already shows partial burial before the hook. The loose skin still reaches below the platform after settling. All four secured images show very little of the body above the truck hardware. The 474 samples (38.0%) are within 0.1 mm of the closest point on either solid box, including points inside. This test includes surface contact and provides no penetration depth or rendered hardware clearance. The capture stores aggregate counts and extrema only. It cannot identify affected bones or bound unsampled clipping.

All 15 parts were kinematic while secured and truck collision with the load was disabled. Zero secured load contact callbacks therefore provide no clearance guarantee. Peak joint anchor separation across 14 joints stayed below 9.01 mm throughout. The last load collider reported on all 218 clearance ticks was Processing platform. Contact logs retain counts and only the last counterpart each tick. The most useful follow-up is to isolate loose skin versus support at pickup and pad, then measure bed fit against the visible truck geometry separately from slot timing.

## Earlier captures

- **Editor.** The root loaded-recovery-result.txt dated 02:08 UTC records a PASS. Assets/Editor/Prototype/LoadedRecoveryValidation.cs stages a Raptor by the winch, drives from camp via both bridges and ridge waypoints, then targets (65,43), (35,40), (4,40), (0,12) and (11,0) in XZ. After release it sets truck position back to (0,0.3,0) before launch. Credit and duplicate rejection are checked. This Editor result does not verify driving clear. The file is a summary, without a per-tick route trace or build identity.
- **Packaged delivery component.** Builds/RecoveryPrototype/EnvironmentChecks/result.txt at 12:20 UTC and Builds/CrewPreview/EnvironmentChecks/result.txt at 06:02 UTC record PASS. PrototypeEnvironmentBuildCheck stages a loose small specimen at (11,0,0), calls Launch and checks cash increased. This bypasses transport, operating the switch and duplicate receipt testing.
- **Packaged handling components.** CrewPreview/HaulChecks/result.txt at 08:07 UTC covers isolated hand and reel traction across six species in WildlifeCheck.CheckTraction. DriverPairCheck uses an elevated test deck for the guest hook sequence. CrewPreview/UnloadChecks/20261214-112622-280-UTC is a staged parked unload capture. None establishes live road transport. See Docs/PROJECT_TRACKER.md entries at 01:39 UTC and 07:31 Eastern and prototype-validation/guest-hook-6dcb86a8.
- **Packaged large transport.** Under Builds/CrewPreview/RexBridgeChecks, the four 04:02–04:03 UTC tow.csv files show movement beyond the 10.5 m half-span. All four corresponding result.txt files fail the 0.05 m visible skin depth gate. The reported rail hit counters finish at zero. RexBridgeHaulCheck starts the truck 16.5 m before bridge center, tows along a straight centerline and brakes after the rear clears. It does not drive the next junction or attempt delivery.

| Bridge direction | Samples | Final rear relative to bridge center (m) | Maximum visible depth below deck (m) |
|---|---:|---:|---:|
| West northbound | 867 | 12.388 | 2.435 |
| West southbound | 848 | 12.201 | 2.422 |
| East northbound | 862 | 12.025 | 2.512 |
| East southbound | 853 | 12.582 | 2.298 |

The earlier before-20261213230222 archive includes three historical passes. Keep diagnostic variants separate. At 05:17 UTC RexEnvelopeChecks west-north timed out with no load progress for six seconds and rear +2.678 m. RexTowContactChecks west-north repeated that failure at 05:31, rear +2.423 m. RexDeepDeckChecks at 05:37 got the rear to +11.929 m but still failed with 1.035 m skin depth. These runs do not establish reliable passage or current-build visual acceptance.

## Remaining T. rex comparison

Use the same saved forest and initial truck pose for the large tow. Coordinates below are proposed XZ targets in metres. The Raptor continued through Z 12 without a southbound stop.

1. Start facing west, yaw 270°, at (20,40). Settle the truck on Return road, Y 0.1156. Secure one load normally and verify its state before moving. The open straight to the east leaves room for the trailing Rex. Keep the pickup setup out of the turn score.
2. Approach (10,40), then aim through (2.93,37.07) to (0,30), a nominal 10 m radius left turn centered on (10,30). Continue south to (0,12), the existing last road waypoint before the pad. This is about 44 m of travel including lead-in and clearance. Use ordinary steering and braking. No repositioning once moving.
3. Report truck and cargo traces separately. Require the whole load to leave the junction south of Z 33.5 under support, with the truck stopped facing south, the same receipt ID secured, no cash change and no lost parts. Record time without cargo progress, inner-corner cut, deck or soil penetration, obstacle contacts, ground loss and any clipping independently. Preserve failed traces. A turn pass covers only this segment.

The saved Road_8 flat strip spans Z 33.5–46.5. Road_1 runs south at X 0, nominal Y 0.1128 with shallow basins near Z 29.4, 26.3 and 22.8. Saved road vertices within 1.3 m of center between Z 10 and 33.5 reach Y 0.0298. Inspect for tow snagging as the load straightens. The low roof and sleepers near (9,24) and a redwood near (22.09,25.91) sit southeast of the turn. The swept envelope still needs measurement. Separate random wildlife obstruction from a reproducible geometry failure.

**Large delivery remains a separate endpoint.** PrototypeDeliveryBay uses the loose root within X 6–16, Z −5–5, Y −0.34 inclusive to 5.16 exclusive. Clear the truck colliders and crew from the launch volume. A later full run should preserve the same cargo ID, physically unload and drive clear, then demonstrate one launch credit and no duplicate. Do not infer this result from a route segment, a screenshot or an isolated ledger test.
