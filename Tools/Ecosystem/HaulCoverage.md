# Forest haul coverage, 14 December 2026

**All three T. rex tows cleared the return junction. Two earned $240 once each. The third missed the pad because its loose root stayed east of X 16.** All three Raptor returns earned $90 once each. Both species showed substantial skin clipping.

## Evidence by segment

| Segment | Small bed cargo | Large dynamic tow |
|---|---|---|
| Pickup and handling | CrewPreview guest hook 6dcb86a8 shows loose, hooked and released Raptor on a shared test deck. Capacity checks include securing and unloading with paused physics. | The bridge fixture attaches, reels and secures a full-size 12 m T. rex before driving. |
| Real forest bridges | Editor Raptor loop crosses west northbound, then east southbound. No small-load packaged crossing trace located. | Packaged straight approaches and departures exist in all four directions. Deck clipping and intermittent west-north stalls remain open below. |
| North grades and connecting turns | Editor route includes North haul road, North loop crossroad, North bridge approach, the east elbow and the return to camp. No matching packaged cargo trace located. | No packaged ridge-to-camp tow through the full set of northern grades and turns located. |
| Return junction and pad | Packaged Raptor pickup, powered return, release, driven clearance, launch and duplicate checks passed in three solo runs. | Three packaged T. rex tows completed the turn, stopped clear and released. Two qualified for launch. |

The two sizes need separate evidence. PrototypeWinch.FixedUpdate places secured small cargo in bed slots. Large cargo stays dynamic. The 12 m T. rex is pulled horizontally toward the truck center when torso separation exceeds 9.5 m. Release moves a small body to local (+3.5, +0.5, −1). Large release preserves position at that instant and the loose rig can keep moving. Check actual cargo root, articulation and ownership through the entire motion.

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

### Repeat comparison

The same verifier passed the two additional 20261214 captures in ReturnHaulChecks. Each run retained its own distinct cargo ID, credited $90 and 90 quota without a contract, cleared the truck, destroyed the cargo and rejected both repeat attempts after lockout. All three had 1,073 loaded drive ticks and zero ungrounded truck samples. Aligning on the first drive tick, maximum truck position differences from 125228-117 were 0.89 mm for 125321-582 and zero at CSV precision for 125338-156.

Each loose phase below lists the count below the surface out of 1,247 samples and the maximum depth in metres. Bed counts cover the four secured snapshots in chronological order. All 21 snapshots had 1,247 static hits. No secured snapshot recorded a sample below the static surface.

| Run UTC | Reel ticks | Pickup count / depth | Truck box counts | Release count / depth | Final pad count / depth |
|---|---:|---:|---|---:|---:|
| 125228-117 | 38 | 117 / 0.4781 | 474, 474, 474, 474 | 95 / 0.1634 | 112 / 0.1385 |
| 125321-582 | 40 | 188 / 0.2202 | 400, 399, 400, 400 | 164 / 0.2014 | 128 / 0.1704 |
| 125338-156 | 41 | 130 / 0.4372 | 370, 370, 370, 370 | 195 / 0.3976 | 188 / 0.4014 |

Stationary bed gaps stayed below 0.008 mm across runs. All three driving medians round to 57.36 mm or 57.35 mm, with peaks of 62.79 mm. The next-step COM distance residual stayed below 0.006 mm in every run. Release positions agreed within 0.6 mm. Yet the third run showed a steeply raised tail among the boom supports in secured.png and a sharply folded pose in pad.png. Its final root was highest at Y 0.605 m while its lowest sampled skin reached Y −0.251 m through the 0.150 m platform. This was the deepest final clipping despite the fewest box hits in transit. The repeat evidence separates reliable slot following and payment from variable fallen poses. It cannot isolate which joints, skin weights or collision proxies account for those differences.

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

## Packaged dynamic T. rex returns

Audit each archived directory with `python -B Tools/Ecosystem/rex_return.py Builds/CrewPreview/RexReturnChecks/20261214-130246-170-UTC`, substituting the UTC IDs below. The two deliveries return 0. The captured miss returns 1. The analysis also uses all motion.csv rows, tow.json, result.json and the final pad images. The miss was a valid observation. Its empty launch fields and zero post-launch placeholders are unused.

### Route and contact evidence

The truck started westbound at XZ (20,40), with a 12 m T. rex staged at (30,40). All three pickup overlap checks were clear. Reeling took 104, 102 and 106 ticks respectively. The truck followed the Raptor approach through (10,40), (2.93,37.07), (0,30) and (0,12) without stopping at camp. It continued to (0,8), turned east to (8,0) and curved southeast toward (21,−4). The truck cleared the pad before unloading. No repositioning or correction followed attachment.

| UTC run | Drive ticks | Camp tick | Northern hull / skin Z at camp (m) | Peak horizontal lag (m) | Truck stop XZ (m) | Paid |
|---|---:|---:|---:|---:|---|---:|
| 130246-170 | 1,367 | 883 | 25.288 / 27.046 | 11.521 | 20.769, −3.821 | $240 |
| 130404-327 | 1,370 | 883 | 25.548 / 26.437 | 11.600 | 20.774, −3.825 | $240 |
| 130425-939 | 1,415 | 924 | 26.639 / 26.939 | 11.974 | 20.767, −3.822 | No launch |

At the truck's Z 12 crossing, every recorded hull and baked skin extent was south of the Return road edge at Z 33.5. All 15 parts remained dynamic, with the same cargo ID and winch claim maintained through each drive. The truck stayed grounded at every drive sample. Peak speed across runs was 3.054 m/s. Each loaded COM passed more than 6 m from the nearest route segment under tension.

The load's last reported contact each tick included ApprovedRedwood on 13, 7 and 21 drive ticks and Low hiding roof on 68, 42 and 2. Only the miss recorded Timber sleeper as last contact, on 29 ticks. The logger keeps only one counterpart name per tick. These contacts establish obstacles along the tow path. They do not identify which interaction produced the final orientation.

### Release, settling and readiness

PrototypeDeliveryBay checks the loose transform root against X [6,16], Z [−5,5] and Y [−0.34,5.16) in world metres. The truck overlap and operator checks are separate. Release preserved the root exactly at the call in all three runs. Each then recorded 100 loose ticks at 50 Hz, with all parts dynamic and no claim. The table gives the bounds across those ticks, excluding the instant of release.

| Run | X range | Y range | Z range | Eligible ticks | Final root XYZ |
|---|---|---|---|---:|---|
| 130246-170 | 10.597–11.573 | 1.226–2.308 | 0.570–0.887 | 100 | 10.597, 1.226, 0.858 |
| 130404-327 | 9.972–10.675 | 1.203–2.047 | 0.582–1.007 | 100 | 9.984, 1.225, 0.986 |
| 130425-939 | 16.239–16.432 | 1.472–1.806 | 2.125–2.228 | 0 | 16.272, 1.739, 2.153 |

**X alone explains the miss.** The third root started at X 16.448 at release, came within 0.239 m of the east edge and finished 0.272 m outside. Its final torso COM was (13.000, 0.904, 2.043), inside the pad. The last reported load contact was Processing platform on 92 of its 100 loose ticks. The root sat 3.272 m east of the COM, compared with 2.642 and 2.990 m west in the paid runs. The third pad image shows an upturned body with raised legs. All three final hull bounds extended north of Z 5. Neither visible overlap, COM inclusion nor full hull containment predicts the current root check reliably.

| Run | Root displacement since release (m) | Displacement in last 0.5 s (m) | Final step speed (m/s) |
|---|---:|---:|---:|
| 130246-170 | 1.471 | 0.187 | 0.148 |
| 130404-327 | 1.143 | 0.025 | 0.066 |
| 130425-939 | 0.352 | 0.014 | 0.039 |

These are endpoint distances and a 20 ms finite difference. The field named settled records the end of a fixed window. The first paid root was still moving appreciably. No observation extends beyond two seconds loose, and no earlier sample in that window would have rescued the miss.

Both launches destroyed the original specimen, raising cash from $100 to $340 and quota credit from 0 to 240. No contract matched. Empty-bay repeats after 4.054 and 4.052 real seconds and direct duplicate-ID attempts added nothing. For the miss the fixture stopped before calling Launch. Cash and quota remained $100 and 0 through the last sample. There was no observed bay rejection or duplicate test in that run.

### Clipping is independent of receipt eligibility

Maximum sampled depth below the local static surface in metres. Each snapshot had 1,081 supported skin samples. Release is one second after unloading and pad is two seconds after unloading.

| Run | Pickup | Secured | Turn | Camp | Dock | Release | Pad | Final samples below |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 130246-170 | 1.863 | 1.624 | 1.744 | 1.586 | 1.630 | 1.598 | 2.106 | 329 |
| 130404-327 | 1.899 | 1.256 | 1.416 | 1.536 | 1.583 | 2.147 | 2.303 | 326 |
| 130425-939 | 1.854 | 1.160 | 1.448 | 1.206 | 0.997 | 1.103 | 1.103 | 284 |

Clipping preceded the hook in every capture. Minimum pickup collider bounds were Y 0.113–0.115 near the road at 0.1156 while sampled skin reached Y −1.784. Final collider minima were Y 0.066–0.067 and sampled skin minima were −1.956, −2.153 and −0.953. These extrema can occur at different XZ points. Peak joint anchor gaps stayed below 18.01 mm. The snapshots show a pronounced separation between skin and collider extents, with no per-vertex bone attribution. The deepest final sample occurred in a paid run.

These solo server trials paused wildlife decisions and bypassed cab, remote peer and switch interaction. The evidence establishes driven return and conditional credit. Reliable placement, visible support and a complete bridge-to-camp trip remain open.
