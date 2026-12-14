# Forest haul coverage, 14 December 2026

**Next test the westbound Return road turn south onto Camp road, with a secured Raptor and then a secured T. rex.** It is one return junction with two different load behaviors. The Editor route already exercises this part of the small-load loop. I found no packaged trace of either load completing this turn, and no packaged continuous forest pickup-to-credit run for either size.

## Evidence by segment

| Segment | Small bed cargo | Large dynamic tow |
|---|---|---|
| Pickup and handling | CrewPreview guest hook 6dcb86a8 shows loose, hooked and released Raptor on a shared test deck. Capacity checks include securing and unloading with paused physics. | The bridge fixture attaches, reels and secures a full-size 12 m T. rex before driving. |
| Real forest bridges | Editor Raptor loop crosses west northbound, then east southbound. No small-load packaged crossing trace located. | Packaged straight approaches and departures exist in all four directions. Deck clipping and intermittent west-north stalls remain open below. |
| North grades and connecting turns | Editor route includes North haul road, North loop crossroad, North bridge approach, the east elbow and the return to camp. No matching packaged cargo trace located. | No full ridge ascent, descent, connected turn or return-to-pad trace located. |
| Pad | Packaged host cash increase after staging a loose small corpse on the pad. Editor route includes release, truck relocation, launch and exactly-once credit. | No packaged delivery of a large body from a driven tow located. A successful crossing alone says nothing about getting its root onto the pad. |

The two sizes need separate evidence. PrototypeWinch.FixedUpdate places secured small cargo in bed slots. Large cargo stays dynamic and is pulled toward a point behind the truck, 9.5 m for the 12 m Rex. Release moves a small body to local (+3.5, +0.5, −1). A released large body stays where it came to rest. Check actual cargo root, articulation and ownership through the entire motion.

## What the captures establish

- **Editor.** The root loaded-recovery-result.txt dated 02:08 UTC records a PASS. Assets/Editor/Prototype/LoadedRecoveryValidation.cs stages a Raptor by the winch, drives from camp via both bridges and ridge waypoints, then targets (65,43), (35,40), (4,40), (0,12) and (11,0) in XZ. After release it sets truck position back to (0,0.3,0) before launch. Credit and duplicate rejection are checked. The final drive off the pad remains unverified. The file is a summary, without a per-tick route trace or build identity.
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

## Smallest proposed paired segment

Use the same saved forest and initial truck pose in separate runs. Coordinates below are proposed XZ targets in metres. No new trial was run.

1. Start facing west, yaw 270°, at (20,40). Settle the truck on Return road, Y 0.1156. Secure one load normally and verify its state before moving. The open straight to the east leaves room for the trailing Rex. Keep the pickup setup out of the turn score.
2. Approach (10,40), then aim through (2.93,37.07) to (0,30), a nominal 10 m radius left turn centered on (10,30). Continue south to (0,12), the existing last road waypoint before the pad. This is about 44 m of travel including lead-in and clearance. Use ordinary steering and braking. No repositioning once moving.
3. Report truck and cargo traces separately. Require the whole load to leave the junction south of Z 33.5 under support, with the truck stopped facing south, the same receipt ID secured, no cash change and no lost parts. Record time without cargo progress, inner-corner cut, deck or soil penetration, obstacle contacts, ground loss and any clipping independently. Preserve failed traces. A turn pass covers only this segment.

The saved Road_8 flat strip spans Z 33.5–46.5. Road_1 runs south at X 0, nominal Y 0.1128 with shallow basins near Z 29.4, 26.3 and 22.8. Saved road vertices within 1.3 m of center between Z 10 and 33.5 reach Y 0.0298. Inspect for tow snagging as the load straightens. The low roof and sleepers near (9,24) and a redwood near (22.09,25.91) sit southeast of the turn. The swept envelope still needs measurement. Separate random wildlife obstruction from a reproducible geometry failure.

**Delivery remains a separate endpoint.** PrototypeDeliveryBay uses the loose root within X 6–16, Z −5–5, Y −0.34 inclusive to 5.16 exclusive. Clear the truck colliders and crew from the launch volume. A later full run should preserve the same cargo ID, physically unload and drive clear, then demonstrate one launch credit and no duplicate. Do not infer this result from a route segment, a screenshot or an isolated ledger test.
