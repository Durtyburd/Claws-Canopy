# Player-operated Raptor return

## Verified pickup through voluntary exit

The 14 December 2026 capture **134757-842 passed the straight segment**. The local operator hooked and reeled a fallen Raptor, secured it, drove 5.464 m west, braked and exited onto supported ground. The load remained secured. The trial ended before the junction.

Recheck the existing evidence from the project root.

```powershell
python -B Tools/Ecosystem/player_return.py Builds/CrewPreview/PlayerReturnChecks/20261214-134757-842-UTC
```

The verifier returned 0. I also joined input.csv and motion.csv by tick and checked result.json. All 394 pairs matched in phase and identity. Consecutive fixed times differed by 0.020 s within 0.0000011 s. The first and last records span 7.86 simulated seconds. These timestamps do not measure wall time or the unscaled Use timer. A terminal capture PASS alone does not establish the outcome.

The operator was network ID 3, the truck and winch ID 1, and the Raptor ID 4 with cargo ID `1bc768afdd344907a4fb355913a2ff63`. Cash stayed at $100 and quota credit at 0. The keys below are the bindings recorded for this run.

| Ticks | Evidence |
|---|---|
| 1–15 | Grounded start at (28.164, 0.196, 42.000). The operator was 2.604 m from the torso and 8.406 m from the truck pivot. Both paths were clear. Cable length was 5.072 m. The eye ray resolved ID 4 at tick 15. |
| 16–101 | Held Use (E). Pending ID 4 persisted through tick 99. One body command arrived at 101, hook target became 4 and revision advanced from 1 to 2. |
| 102–191 | Turned west, walked with Forward (W), then released it. X decreased by 5.520 m at Z 42. The operator stopped 3.316 m from the pivot, within the 5 m winch range. Cable length was still 5.054 m. |
| 192–233 | Held Reel (R) through 232. Server reel input started at 194. Cable length crossed 3.5 m from 3.532 at 231 to 3.462 at 232. Secure (T) at 233 produced one winch command, revision 4 and one bed load at 3.392 m. All 15 parts remained kinematic from 233 through 394. |
| 234–247 | The ray resolved truck 1 at 243–244. A fresh Use at 244 preceded the first action receipt and driver ID 1 at 247. |
| 248–354 | Forward pulses moved the truck from X 20 to 14.963 at Z 40. Peak speed was 3.124 m/s. Server throttle was zero from tick 347. |
| 355–380 | Brake (Space) began at 355. Server brake was first observed at 357, a two-tick delay. Speed fell below 0.15 m/s at 366. All 15 ticks through 380 retained the driver, brake and zero throttle. The truck stopped at X 14.536, another 0.427 m past tick 354. |
| 381–394 | Fresh Use with Brake held at 381. Brake stayed held until the second action receipt and driver release at 384. Keys were neutral from 385, server brake cleared at 387. All ten landing samples showed standing, grounded, static support and no driver. |

The driver exit query returned (13.536, 0.216, 36.600). The last player position was (13.536, 0.196, 36.600), 0.020 m lower with matching XZ. Truck ground support remained true throughout. Peak recorded joint gap was 0.0091 m or less. Peak bed slot gap from the cab press onward was 0.0625 m or less. No skin snapshots were taken in this arm.

The Windows development fixture used `-csdev -cs-player-return-check` in a focused, slotless, listener-disabled local night. Wildlife decisions were paused, the truck and animal were staged and the grounded operator was placed before pickup. Virtual keyboard and mouse events exercised the mapped player path. The operator stayed in normal movement mode. Command counters record receipts, with outcomes checked through ownership, motion, driver and support fields. This is one solo observation. It does not cover a remote player, physical keyboard timing, clipping, unloading or launch.

## Verified turn, dock and unload

**The 14 December 2026 capture 140041-781 passed through mapped unload.** The loose Raptor root stayed within the pad for all 100 post-release samples. The truck remained parked at the dock. No launch or payment was attempted.

Recheck this capture from the project root.

```powershell
python -B Tools/Ecosystem/player_dock.py Builds/CrewPreview/PlayerDockChecks/20261214-140041-781-UTC
```

The verifier returned 0 for `docked-unloaded`. An independent join of input.csv and motion.csv matched all 1,674 ticks with no gaps. Operator 3, truck and winch 1, Raptor 4 and cargo ID `143421e70b5544e9ba9c764dd3bba3db` persisted throughout. The focused Windows development mode used `-csdev -cs-player-dock-check` and the same staged solo setup as the straight check. ReturnHaulCheck.cs supplies the route and motion logging. The dock logic now resides in PlayerReturnCheck.cs.

| Ticks | Recorded sequence |
|---|---|
| 1–204 | At pickup, the operator was 2.847 m from the torso and 8.304 m from the truck pivot. Use (E) pinned body 4. One body command at 115 established the winch claim and revision 2. Forward (W) brought the operator within 3.297 m of the pivot. |
| 205–261 | Reel (R) took the cable from 3.556 to 3.485 m across ticks 247–248. Secure (T) at 249 advanced the revision to 4. The eye ray hit truck 1 at 259–260. Use at 260 preceded driver entry at 261. |
| 262–1539 | The driver followed all 11 segments through the west-to-south Return road bend and the south-to-east pad approach. Both mapped steering keys (A and D) and both signed server axes were recorded. Yaw was 185.10° at the end of segment 5 and 99.28° at the end of segment 10. |
| 1540–1559 | The final Brake (Space) request began at 1540. Server brake was true from 1541 through exit. Ticks 1545–1559 retained the driver, zero throttle and speed below 0.15 m/s. |
| 1560–1571 | Use with Brake held at 1560 preceded driver exit at 1561. Neutral input followed at 1562. Ten standing samples confirmed static support and grounding. The operator stood at (12.611, 0.147, 6.955), 0.020 m below the predicted foot position, north of the pad and 3.544 m from the truck pivot. |
| 1572–1574 | One mapped Release (G) at 1572 produced the second winch command at 1574. Revision advanced from 4 to 5. The bed emptied, hook and claim were absent and all 15 parts became dynamic. |
| 1575–1674 | The operator stayed on foot with neutral input. The same body remained loose for 100 fixed ticks, or two simulated seconds. Cash stayed at $100 and quota credit at 0 throughout the trial. |

The truck covered 59.70 m in XZ across the trace. The 1,278 drive samples span 25.56 simulated seconds of input. Peak speed was 3.526 m/s at tick 1026, above the 3 m/s steering target and below the 5 m/s abort. Peak distance from the active route segment was 0.416 m at tick 1356. Truck ground support stayed true throughout. The stop at XZ (11.800, 3.505), yaw 86.85°, was 0.200 m and 3.15° from the intended pose. All 15 parts were kinematic from tick 249 through 1573. Peak driving bed-slot gap was 0.083 m and maximum recorded joint gap was 0.00901 m or less.

### Release timing and pad evidence

The report's `released` field and motion.csv root columns read the cargo transform. The production ragdoll relocation writes the rigidbody pose. At tick 1574 the transform still showed the bed pose (10.246, 1.554, 3.200), while the torso center of mass moved 3.450 m. Its displacement agreed within 0.00002 m with the shift from the prior root to the projected target (10.994, 0.650, −0.045). The trace lacks a separate rigidbody position sample at the command, so it cannot establish the exact instant of transform synchronization.

The first loose-window root at tick 1575 was (11.012, 0.698, −0.057), 0.053 m from the projected target. It finished at (10.799, 0.683, −0.031), 0.216 m from that first loose sample. These are the two endpoints to use for settling displacement. The position changed by 0.0025 m over the last half-second.

| Root coordinate | Pad bounds in world metres | Minimum margin over 100 loose ticks |
|---|---|---:|
| X | 6 to 16 inclusive | 4.750 m |
| Y | −0.34 inclusive to 5.16 exclusive | 0.968 m |
| Z | −5 to 5 inclusive | 4.943 m |

This verifies one local mapped return and placement. It does not establish skin clearance, remote replication, truck departure, switch interaction or launch credit. The parked truck must still clear the pad before a delivery attempt.

## Player delivery through the orbital switch

The packaged `-csdev -cs-player-delivery-check` capture completed as `player-delivered`. Replay from the project root with

```powershell
python -B Tools/Ecosystem/player_delivery.py Builds/CrewPreview/PlayerDeliveryChecks/20261214-141044-407-UTC
```

The verifier returned 0. This run repeated the mapped pickup, drive, supported exit and unload in its own first 1,670 ticks. The next 1,652 ticks in `delivery.csv` continued without a gap. The same Raptor ID `3e744e63ee004dd38d742f4ce44080f9` remained loose on the pad until launch.

| Event | Observed result |
|---|---|
| Re-entry and departure | The first hit for mapped Use was Chassis at 2.199 m. The operator drove clear, braked to a stop at truck XZ (20.906, 3.510), then used the voluntary exit. |
| Landing and walk | Ten supported samples confirmed the landing at (21.980, 0.030, 6.887), 0.020 m below the predicted foot height. The operator walked around the pad via XZ (3.981, 7.000) and (4.000, −6.040) to (5.120, −6.006). |
| First Use at tick 2413 | With truck and crew clear, the eye ray first hit OrbitalButton at 2.260 m. “Launched 1 specimen” accompanied a cash change from $100 to $190 and quota credit from 0 to 90. The body despawned from both local registries. No contract bonus applied. |
| Empty retry | After 895 wait ticks the notice had cleared and the four-second lockout had expired. A fresh Use at tick 3309 dispatched at 3312, 4.074 s of real time after the first dispatch. OrbitalButton was again first at 2.260 m. “Place a loose carcass or fallen crewmate on the pad” appeared. Cash stayed at $190 and quota at 90 through ten confirmation ticks. |

The verifier rejected 24 individually altered in-memory copies, including broken tick continuity, wrong identity, missing landing support, wrong first hit, premature retry, missing despawn and duplicate payment. The archived files were unchanged.

This was one focused Windows development run with mapped virtual keys, staged pickup, paused wildlife and a slotless solo host with its listener off. The fixture used ordinary player controls after staging. The run leaves physical keyboard input, remote replication, active wildlife interference, contract bonuses and visible cargo clipping unverified.

## Live wildlife during delivery

The focused solo preview used `-csdev -cs-player-delivery-check -cs-live-wildlife`. The listener stayed off and no save slot was used. The host chose seed `-1190638176`. Replay the recorded evidence from the project root with

```powershell
python -B Tools/Ecosystem/player_delivery.py Builds/CrewPreview/PlayerLiveDeliveryChecks/20261214-142518-561-UTC
```

The verifier returned 0. The fixture paused only the selected Raptor **net 4** for pickup staging. Cargo `c77e4ce48ced4844a65ed6bc97ff7176` followed the mapped route to launch, paid $90 once and despawned. The empty retry 4.066 s later gave no additional credit.

### Wildlife activity

The initial observation and 3,266 route ticks each contained the same 14 unrelated actors. The verifier joins the roster to the operator, truck, phase, fixed time and seed, excludes the staged ID, checks living actors remain enabled and recomputes 3D ranges. It requires movement and a recorded active branch for a successful live run. The per-actor audit below excludes the setup-to-pickup interval and sums successive horizontal movements.

| Species | Network IDs | XZ path in metres, in ID order |
|---|---|---|
| Raptor | 5, 6 | 61.00, 76.68 |
| Iguanodon | 7 | 36.74 |
| Parasaurolophus | 8, 9, 10 | 60.17, 49.95, 57.64 |
| T. rex | 11 | 61.79 |
| Compsognathus | 12–16 | 67.99, 57.89, 78.66, 62.23, 62.71 |
| Pachycephalosaurus | 17, 18 | 65.69, 63.02 |

All 45,724 route observations were alive and enabled. The last recorded AI branch was Ecology in 43,624 observations and Cover in 2,100 (5, 12 and 16). Together the animals travelled 862.15 m. Each reached at least 18.47 m from its first recorded route position. A branch label reports the latest update and cannot establish the number of fresh decisions.

### Exposure and damage

The operator was exposed on foot outside the ship for 1,720 route ticks (34.40 simulated seconds). The closest living animal to the operator was Parasaurolophus 10 at 45.156 m on walk tick 2182. The closest to the truck was Parasaurolophus 8 at 46.414 m on drive tick 827. These are distances between transform positions. They do not establish line of sight or aggression.

From before the 0.65 s setup wait through the terminal sample, recorded HP stayed at 100 and truck health at 100%. Effective invulnerability was off. Sampled impact magnitude stayed zero, including while driving. The verifier reports first changes with phase, tick and elapsed simulation time separately from payment. Sampling can miss transients between records. This seed demonstrates normal delivery alongside moving wildlife. Close interference, damage recovery and remote play remain untested here.

The separate capture `20261214-142626-555-UTC` (seed 62925097) also paid $90 once for staged Raptor 4, cargo `825dd2c90b73405aac2558f37ba1e6a3`. All 14 unrelated actors moved, totalling 979.98 m over 3,265 route ticks. During 1,725 exposed ticks the closest was Compsognathus 16 at 67.666 m. The nearer 60.023 m Raptor observation occurred while driving. No health or impact changes were recorded.

Five in-memory controls on the first capture confirmed rejection of the staged ID in the roster, a disabled living animal, a changed seed, all modes marked inactive and a missing final observation.

## Close Raptor approach during pickup

The separate focused Windows development arm requires `-csdev -cs-player-delivery-check -cs-live-wildlife -cs-close-encounter` together. The slotless local host keeps its listener off. After operator settling, the fixture checks support and capsule clearance 6 m east, then places one other living Raptor there facing west. The normal AI chooses its response. There is no retry, forced pursuit or scripted damage.

Replay the packaged capture and focused offline controls from the project root with

```powershell
python -B Tools/Ecosystem/player_delivery.py Builds/CrewPreview/PlayerCloseDeliveryChecks/20261214-153816-246-UTC
python -B Tools/Ecosystem/test_player_delivery_close.py
```

The verifier joins `encounter.csv` to the independent roster, exposure, input and motion records. Displacements are measured from the placed pose and settled operator position. Only post-start route samples with the same live, enabled Raptor within 5 m in 3D of an exposed operator outside the ship qualify. A qualifying sample establishes proximity only. The verifier reports the route outcome and impact separately. Exit 0 requires both proximity and a verified single payment with a clean retry. Exit 1 indicates an adverse outcome or absent proximity. Exit 2 indicates invalid or incomplete evidence. Audio is independent of these results.

The lead's packaged run used seed 300255404. Raptor 5 started at XZ (34.022, 42) opposite the operator at (28.022, 42). It spent 11 samples in RaptorFreeze and 140 in RaptorStalk. Eight consecutive exposed samples qualified at ticks 96–103. Range first reached 4.999 m while facing west and reached a minimum of 4.921 m on tick 102. Although the walk input had started, the operator had moved 0 m at that point. The Raptor had moved 1.079 m. The operator's first 0.08 m step appears at tick 103.

Raptor cargo 4 (`7334102357844413a1a42d0bbf76e9e2`) was claimed at tick 92, secured at 221 and released at 1530. Cash rose from $100 to $190 and quota credit from 0 to 90. The empty retry 4.064 seconds later added nothing. HP stayed at 100, effective invulnerability was off and sampled impact remained zero. This run verifies continued pickup and payment during a close approach. Recovery after damage remains untested.
