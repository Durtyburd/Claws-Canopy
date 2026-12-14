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

## Proposed separate turn, dock and unload gate

**Plan only.** Reserve a separate opt-in mode and run folder. Keep the straight check as a control. Reuse the mapped sequence through cab entry and continue west through the first turn without the short stop.

1. Follow the existing ReturnHaulCheck small-load polyline from (20,40) through (10,40), (2.93,37.07), (0,30), (0,12), (2.34,5.84) and (8,3.5) toward (12,3.5), facing east. Share the lookahead calculation. Apply only mapped Forward, Left, Right, neutral and Brake inputs. Use measured yaw and speed with feedback at the observed command cadence. Log requested keys, server axes, closest segment, cross-track error, actual yaw, speed and first missed waypoint. Keep the same cargo and driver identities, claim, one bed load and frozen parts. No corrections to poses or direct truck controls.
2. Propose a 60 simulated second driving cap, 3 m/s target on straights, slower bends and final approach, 5 m/s abort and 3 m maximum path departure. Start braking from measured speed with allowance for input latency. The 0.427 m coast and stop above is one observation. Score the actual dock separately within 1 m and 15° of target. Retain 15 driven brake ticks with zero throttle and speed below 0.15 m/s, fresh Use while holding Brake through exit, neutral on foot and ten supported samples.
3. At the earlier direct-drive stop (11.740, 3.448) and yaw 85.29°, the yaw-only driver anchor projects to XZ (12.458, 6.919). The horizontal pivot distance is 3.544 m. The authored small unload projects near (11.030, −0.122). This places the operator north of the pad and the root on it in that example. Measure the real exit and full 3D distance on the new route. Keep a blocked exit or operator outside 5 m as a distinct outcome.
4. After the ordinary action cooldown, require a fresh mapped Release while on foot, the same winch ID and current operation revision. Verify one additional winch command, a revision advance, empty bed, no hook or claim and all parts dynamic. Observe the same loose root for 100 fixed ticks. Record X, Y and Z margins against the existing pad bounds and when the root leaves or returns. Separate unload refusal, lost identity, placement miss and capture failure. Keep cash and quota unchanged. End with the truck parked. Truck clearance, switch operation, credit and duplicate checks belong to a later gate.

The existing direct-drive runs establish the geometry of one approach. They do not establish controllability with discrete steering, driver exit support at the mapped stop or successful player unloading.
