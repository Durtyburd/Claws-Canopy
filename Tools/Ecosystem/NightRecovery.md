# Recovery night, seed 180158199

The host passed at 00:40:59 UTC on December 14, 2026. NightRecovery.log recorded 1,200 seconds and three predation deaths. The CSV contains 15,561 rows across 1,197 complete snapshots. Its last sample was at 1,199.61 seconds. The offline analyzer found no coverage issues.

Ten animals survived. Seven were hungry and eight thirsty. Survivors comprised three Raptors, two Compys, two Pachycephalosaurus, one Iguanodon, one Parasaurolophus and one T. rex. Compys #27, #24 and #23 first appeared dead from predation at 114.30, 536.28 and 552.33 seconds respectively.

## Attribution

All 3,037 walking stall observations across 155 episodes occurred in Ecology. Zero heading means steering found no usable direction. An accepted heading does not establish that the motor advanced. Each row below counts observations at roughly one-second intervals, including time before death.

| Animal | Zero heading | Accepted heading | Episodes | Longest stall timer (s) |
|---|---:|---:|---:|---:|
| 17 | 219 | 70 | 13 | 167.6 |
| 18 | 0 | 23 | 7 | 11.0 |
| 19 | 0 | 619 | 8 | 270.0 |
| 20 | 67 | 146 | 47 | 27.1 |
| 21 | 907 | 6 | 14 | 293.6 |
| 22 | 0 | 74 | 29 | 14.0 |
| 23 | 0 | 5 | 2 | 7.0 |
| 24 | 4 | 16 | 3 | 18.0 |
| 25 | 130 | 22 | 5 | 134.5 |
| 26 | 638 | 0 | 4 | 613.2 |
| 27 | 0 | 0 | 0 | 0 |
| 28 | 0 | 53 | 12 | 11.0 |
| 29 | 0 | 38 | 11 | 14.1 |

Of 70 stationary Rest spans with unmet needs, 69 recorded Ecology and one was a single Inactive startup sample. The longest was #18 at 5.02 seconds. No qualifying span had an interrupt increase within it. Cover appeared in 401 living rows. No living rows recorded Stalk or CrewPursuit. The trace cannot explain the cause of an individual interrupt.

- #21 remained at (12.316, 0.121, 75.665) from 235.63 seconds to expiry, with 902 interrupts. Brief activity changes reset the walking timer.
- #26 remained at (−125.315, 1.673, 55.057) for 658.32 seconds with 622 additional interrupts. #25 remained at (10.249, 0.140, 25.876) for 133.4 seconds. Both need separate geometry checks.
- #17 stayed at (−137.557, 0.030, 58.210) for 232.81 seconds while mostly hunting #26, then resumed movement.
- #23 died near the bank and settled at (−59.352, −2.291, 68.958). Raptors #19 and #17 recorded 595 and 40 Feed flags respectively targeting these remains. #19 stayed 3.85–4.07 m horizontally from the goal during those flagged samples. It drank and selected the remains again.

## Offline Feed experiment

Run `python -B -m unittest discover -s Tools/Ecosystem`. The model in `meal_memory.py` replays #19 from 559.35 to 564.37 seconds using sample intervals. It defers #23 until 576.37 seconds. This predicts one decision under the model, not a measured gameplay outcome.

Each animal retains at most two failed identities and locations for 12 seconds each. A half metre of 3D progress resets the five-second active effort timer. Moving the meal by over one metre permits reconsideration. Filter only perceived, edible candidates before choosing the nearest. Prior failures do not block a different carcass at the same position or another animal. Carried remains are ineligible.

The caller must supply only active approach time, pause on steering retries, clear active effort when abandoning the attempt, and distinguish horizontal arrival outside 3D reach from valid feeding. Keep existing detection, same-bank, visibility, claim checks, consumption timing and meal value. The model does not simulate the controller or adjudicate claims.

## River outcrop comparison

Both #21 and archived Raptor #18 approached southward in Roam across the middle rock toward the inner rock. #21 moved from (12.544, 0.544, 76.772) to the fixed location in one sample interval. The packaged outcrop check independently reported zero valid bearings at both stuck poses. The sampled trace cannot establish exact intervening steps.

The offline mesh comparison changed only the translation of scene instance 1648557647. The inner support is at y=0.04149 m, with the sloping bank at approximately −0.705 m below #21. Recompute Y from support plus 0.08 m skin and translate the test poses with the rock. Each number pair below is #21 then #18. Grid counts use walkable inner-rock points with clear starting capsules on a ±0.30 m square at 0.05 m spacing.

| Translation (m) | Accepted bearings of 360 | Grid points with no exit / clear starts |
|---|---|---|
| Unchanged | 0, 0 | 2/115, 3/127 |
| Y −0.15 | 0, 5 | 9/70, 13/96 |
| Y −0.25 | 0, 5 | 12/51, 7/89 |
| Y −0.35 | 7, 11 | 11/37, 0/81 |
| Z +0.15 | 82, 86 | 0/82, 0/94 |
| Z +0.25 | 92, 95 | 0/58, 0/71 |
| Z +0.35 | 100, 103 | 0/32, 0/47 |

Lowering creates nearby traps. The two larger northward shifts overlap the middle rock at both translated starts. Test Z +0.15 first. Both starts are clear and only the −128° steering offset passes for their recorded goals. At the original unshifted Raptor XZ, none of the nine offsets pass despite eight valid one-degree bearings. Verify physical uphill clearance with actual approaches and goal changes. The geometry model approximates FBX triangulation and capsule contact. Its control matched zero exits with one rejection category differing by one bearing. No scene edits were made.

## Earlier recordings

Seed −1719103292 had 11 survivors, 152 episodes and a longest qualifying Rest of 6.02 seconds. Seed −1539486963 had eight survivors, 103 episodes and a longest qualifying Rest of 819.66 seconds. Both lack movement modes and interrupt counts. Different seeds and survival exposure preclude causal attribution.

Recovery CSV SHA-256 `A2E04B573805989BE1CC9B28C0FEAFE61EDE23C59B73EFA0786A3593CD866933`.
