# Ecosystem handoff — December 13

Seth’s standing instruction for the Ecosystem Architect is to send each meaningful ecosystem update directly to the dino_game_lead chat. Include changes, test evidence, outstanding risks and integration needs. Keep this handoff current.

Ready for lead integration against 72325ba and the in-progress meal pose work. Only Assets/Scripts/Prototype/Wildlife.cs and WildlifeCheck.cs changed in this pass.

- Wildlife indexes local candidates in 48 m cells on decision frames. Threats use visible pursuit or proximity. Lost prey prompts a short last-sighting search. Hunters close faster than fleeing targets and must face a visible target within reach. Wildlife.Meal still signals stationary consumption.
- WildlifeCheck keeps the existing rig, movement, needs and crew checks. A raised test runway isolates a live T. rex and Compy. Normal server updates must pass satiation, solid cover, loss of sight and fear expiry, then pursuit, escape, death, feeding and hunger relief. Expect the same unclaimed cargo ID and values 90 → 68 → 54. Check the player log for Hunt transitions and the final salvage line.
- Standalone Unity Roslyn compile passed with the new HUD partial included. A temporary straight-line harness ran Wildlife.cs with simulated motor, visibility and cargo. All 32 cases passed at 15/30/60/120 Hz in both actor orders. Meals finished in 5.87–6.33 s. This excludes Unity geometry, animation, physics and Mirror.
- Lead owns the next packaged wildlife checkpoint. The 22:37 UTC preview predates these changes. Verify server and observer death, pose release and cargo consistency. PrototypeHuntTarget still needs lead review of its replicated meal reset on death or damage.
- For a separate long host run launch the development preview with -csdev -cs-wildlife-check -cs-wildlife-night outside the short checkpoint timeout. After the ordinary checks, a fresh forest night writes WildlifeChecks/night.csv once per second until NightExpired. Group by species and ID, count unique predation victims, and inspect the final sample before despawn. Stuck means attempted movement within 0.5 m for at least five sampled seconds. Inspect repeated flags in context. The full night and remote checks remain unrun.

## Offline night review

Run `python Tools/Ecosystem/analyze_night.py Builds/WildlifePreview/WildlifeChecks/night.csv` from the Unity project. The default 1200 seconds matches LoggingForestBlockout. Set `--seconds` for other night lengths. JSON reports species survivors and hungry/thirsty survivors at the last shared frame, unique victim IDs across all samples, stall episodes and longest reported stall. Needs use rounded CSV values at 0.67 and 0.72 so near-threshold counts are approximate.

Exit 0 means expected coverage, 1 incomplete and 2 unreadable or incompatible. Gaps over 1.5 s split stalls. Missing actors never imply death. Compare against the packaged result and starting roster because the CSV has no expiry marker and cannot reveal actors absent throughout.

`python -B -m unittest discover -s Tools/Ecosystem -v` passed six synthetic tests in test_analyze_night.py. A separate CLI smoke passed 28,800 synthetic rows and a duration mismatch. No real night.csv was available. No gameplay changes in this step.

### Full-night risks from source review

- Wildlife.CanHunt allows TRex to hunt every other species. Fixed starts have no live reserve. Compare unique victims with remaining offer species and total salvage across several seeds before tuning a reserve. The CSV needs offer and value data for quota claims.
- Decide commits to water for 60 s or plants for 25 s and can immediately select the same unreachable site. Walk resets its blocked timer on a clear probe even if the controller fails to advance. Investigate long stalls and repeated saturated needs, then test a temporary failed-site exclusion and distance-to-goal progress check.
- Drink outranks a tied hunger score. At both needs capped, unreachable water can starve feeding. Test a blocked bank beside reachable food. Re-score alternatives after failed progress.
- Flee can refresh at close range even with a satiated predator. Check sustained flight near banks and repeated cancellations of the 2.4 s consumption window. Separate direct pursuit from passive proximity if field data confirms this.

## Needs experiments during integration

No Unity edits. Run `python -B -m unittest discover -s Tools/Ecosystem -v`. All 12 tests passed, including six new comparisons in test_needs_policy.py. The candidate is a simplified decision model with one site per need and 0.25 s ticks. A separate temporary harness ran current Wildlife.cs with pinned movement and mocked sensing at 15/30/60/120 Hz. Across 20 baseline checks it reproduced persistent Drink, Graze and Flee after 10 s. The candidate still needs Unity validation.

1. Compare available destinations when both needs latch. With no meat or prey, current Decide prioritizes water even at hunger 1 and thirst 0.74. Prefer the higher need, then the nearer site on an exact tie, then water on equal distance. Preserve existing single-need fallbacks.
2. On food or water approach, require 0.5 m improvement in best distance within five seconds. If stalled, temporarily exclude that site for 12 s and reselect. Keep failure memory through steering interrupts and clear it on night reset. The model reached the alternate need within 10 s, allowed retry and gave no relief when both paths failed. Test winding detours before adopting thresholds. Protect the actual 2.4 s stationary meal window.
3. For a visible passive predator inside six metres, trigger a single 2.7 s escape on entry. Re-arm after separation. Active pursuit must still interrupt immediately. A pinned grazer remained in Flee for eight seconds under the existing rule but finished eating in the candidate. Track entries per predator in production and test sight flicker, multiple predators and a newly active hunt.

## Needs implementation and verification

After the 22:48 UTC wildlife-build pass, changed only Wildlife.cs under Assets. WildlifeCheck.cs stays with the lead. The packaged preview DLL predates this needs change.

- Grazers now compare available food and water by urgency, then straight-line distance, then water. Existing prey and carcass preferences remain. Five seconds of attempted approach without 0.5 m progress excludes that site within 1 m for 12 s. A different nearest destination can still qualify. ForestHabitat currently returns only the nearest site, so a stationary animal may need to roam before finding a second one.
- Passive predator proximity prompts one escape. Two seconds without close sight re-arms it. Active hunting remains an immediate threat. Meal duration remains 2.4 s.
- Run `python -B Tools/Ecosystem/run_wildlife.py` on Windows with Unity installed. Set UNITY_EDITOR_DATA for a custom Editor/Data location. It compiles Wildlife.cs, OfflineStubs.cs and WildlifeTests.cs into a temporary directory without opening Unity. 108 assertions passed at 15/30/60/120 Hz with stalled controllers, rejected steering, site changes, cooldowns, tie breaks, interrupted sight, renewed pursuit and both hunt update orders. The first retry assertion sampled a still-blocked motor at one instant. The corrected fixture clears the obstacle and checks both sides of cooldown. The full standalone project compile passed and 12 Python tests passed.
- Lead verification still needed for actual terrain detours, meal release and paired gameplay. Straight-line doubles do not simulate collision, animation, replication or bank geometry.

## Same-bank fallback after the 22:51 UTC build

Wildlife.cs now supplies two recent failed destinations per animal and resource to ForestHabitat.cs. Its existing nearest-site pass skips those patches for their separate 12 s cooldowns. Alternatives must pass same-bank and standing-room checks and a short first-stride probe for the requesting motor. This adds no per-frame index scans. With no usable alternate the animal can pursue another need or roam until retry. A clear initial stride cannot guarantee the full path.

Tools/Ecosystem/run_wildlife.py now compiles both production files. OfflineStubs.cs substitutes level ground, occupancy and motor responses. WildlifeTests.cs seeds the real buckets. All 144 assertions passed at four frame rates, including drinking and grazing at the nearest valid alternate, rejection of the far bank, failed patches, missing starting ground and occupied sites, independent actors, no usable fallback, two stalls and cooldown expiry. All 12 Python tests and the standalone project compile passed. The 22:51 build predates this fallback. Check forest detours and fallback probe cost in the next integration run.

## Twenty-minute benchmark and social audit | December 13

Run `python -B Tools/Ecosystem/run_wildlife.py --night`. [Recorded output](../Tools/Ecosystem/NightResults.txt) includes the per-seed fingerprints and timings. NightBenchmark.cs runs the actual Wildlife.cs and ForestHabitat.cs at 30 Hz for 1,200 seconds with seeds 19, 41, 73, 101, 211 and 503. Each scenario starts 13 actors. The six placed animals use rounded scene XZ coordinates. The groups use host offset ranges with no terrain rejection, synthetic IDs and forward-facing starts. OfflineStubs.cs now models yaw steering, accumulated damage and the four-meal cap. No gameplay files changed.

The flat fixture uses a level bounded plane, a two-metre impassable river strip and regular indexed water and plant sites. Pin90 holds the Parasaurolophus stationary for the first 90 seconds. Open removes the movement barrier but keeps same-bank sensing and resource rules. Each result matched a second execution within the same process, including one-second position, need, state, health and meal fingerprints plus query totals. This is local repeatability only. All 212 C# assertions and 17 Python tests passed.

| Six nights per case | Deaths / duplicate events | End hungry / thirsty | Median time hungry / thirsty | Stalls / longest | Median process CPU per night |
| --- | --- | --- | --- | --- | --- |
| Flat | 35 / 0 | 10 / 5 | 21.18% / 15.30% | 74 / 16.5 s | 62.5 ms |
| Pin90 | 35 / 0 | 11 / 6 | 21.68% / 16.84% | 138 / 86.6 s | 62.5 ms |
| Open | 34 / 0 | 9 / 7 | 21.09% / 16.55% | 0 / 0 s | 54.7 ms |

Percentages use each night's living actor ticks at hunger ≥0.67 or thirst ≥0.72. End counts can overlap. A stall begins at five seconds of continuous walking intent within 0.5 m of an anchor. Brief movement interruptions can split a pinned interval. Deaths count unique Predation victims per night, cross-checked against final living counts.

| Species | Initial across six nights | Flat survivors | Pin90 survivors | Open survivors |
| --- | --- | --- | --- | --- |
| Raptor | 18 | 15 | 15 | 15 |
| Iguanodon | 6 | 6 | 6 | 5 |
| Parasaurolophus | 6 | 6 | 6 | 4 |
| TRex | 6 | 6 | 6 | 6 |
| Compsognathus | 30 | 9 | 9 | 11 |
| Pachycephalosaurus | 12 | 1 | 1 | 3 |

Flat averaged 2.48 linecasts, 198.00 ground rays and 175.03 overlap queries per simulated second across 13 starting animals. Query counts are calls into substitutes. CPU includes sampling, excludes startup and uses a coarse process clock. Flat ranged from 46.9 to 156.2 ms per entire simulated night. Thread allocations measured 1,336–1,448 bytes during those loops. These costs cannot predict Unity frame times. No real collider resolution, player interaction, cover, networking, animation or cargo transport was simulated.

### Findings and next checks

- All 74 flat stalls crossed five seconds within 3 m of the river centre. Removing the barrier removed all stalls. Inspect real bank approaches and steering trajectories before changing movement. The synthetic barrier lacks bridge crossings.
- Seed 101 lost all Compys and Pachys. In seed 211 raptor 2 spent 963 seconds hungry and 28 hunting. A 3 m raptor's 1.7× limit excludes the 9 m and 10 m herbivores. Tests reproduced hunger with only oversized prey and successful feeding after adding small prey. Compare against real night data and offer value before approving any population intervention.
- Passive proximity under 6 m re-arms per predator after two seconds without close observation. A second visible predator can start a new escape. A visible hunt within 15 m alarms eligible witnesses even when aimed at another animal. Tests cover habituation, independent predators, sight interruption and hunt override.
- Following uses the nearest visible lower network ID of the same species inside 24 m, only beyond 8 m. A peer at 4 m suppresses following a leader at 14 m. A dead leader's existing position sample can persist until commitment expires. Tests cover this rule, cycle prevention, lost leaders, blocked sight and solitary TRex. No shared panic or group alignment was observed in the selection code.

## Host telemetry revision | 23:09:19 UTC build remains unchanged

The build stamped 23:09:19 UTC began its full check at 23:11:37 UTC. Its original ten columns do not contain position, heading or goal. No separate positional trace was recorded. Use activity and actor attribution only for this recording.

Subsequent builds will append x, y, z (root world metres), targetId (retained Hunt/Feed network identity), goalX/Y/Z (last chosen destination), bank (South if z < 70, otherwise North) and intendedX/Z (cached flat steering heading). A blocked stride can report zero. Empty direction means no current walking intent. Rest, death and cover suppress stale goal or target values. Follow, Flee and Search use position snapshots without a retained target. Bank means river side, not distance to shore, bridge presence or a collision diagnosis. No extra raycasts, lookups of unseen locations or changes to the simulation. No running package was edited.

Changed ObserveNight in WildlifeCheck.cs and read-only sample properties in Wildlife.cs. Tools/Ecosystem/analyze_night.py accepts the legacy and extended headers. It emits per-ID live/needs observations, first sampled death and predation, activity and bank counts for flagged samples, and each stall's first/last observation with the sequence of activities. A single stall can span several states. Old locations are null. A break in samples splits an episode and may leave a pre-gap duration in the next recorded timer. Validation passed standalone project compilation, 232 offline C# assertions including blocked, hidden and dead trace cases, and 19 Python tests including both CSV formats. The new CSV has not yet been written by a packaged host.

### Geometry checked independently of animal locations

The scene's north and south terrain mesh colliders reference Assets/Art/ForestEnvironment/NorthTerrain.asset and SouthTerrain.asset. Reading each serialized 4,141-vertex mesh gave 101 edge vertices at z=78 and z=62 respectively, both y≈−0.05. ForestRiverBanks.BuildSide interpolates each edge at 1 m intervals. Reconstructing its sine offsets and applying ForestHabitat's bridge and perimeter exclusions gives the following ranges in world metres before runtime clearance tests. Floating-point values at exclusion boundaries can shift individual candidates.

| Side | Waterline z at y=−0.62 | Goal z after 0.45 m inland offset |
| --- | --- | --- |
| South | 63.39–65.79 | 62.94–65.34 |
| North | 74.19–76.59 | 74.64–77.04 |

The bed is y=−2.75. CanStep rejects ground below y=−0.92 or with upward normal below 0.788, and checks obstacles and height changes. The bank index excludes points within 9 m of bridge centre lines x=0 and x=65 and beyond |x|=146. The offline benchmark's synthetic z=68/72 sites and central barrier do not reproduce this geometry. A Drink state identifies a water objective, never the actor's current location.

## Completed Windows night 25924099 | 2026-12-13 23:32:14 UTC

The host log confirms 1,200.0 s and result.txt PASS for the 23:09:19 WildlifePreview build. The CSV had 15,561 rows, 1,197 complete samples for 13 actors, final sample 1,199.31 s and no analyzer coverage issues. SHA-256 D2F8233CE0E67ED485DE868AD3AC60977D5AE6EAB65A82A70AD91D7C3CF6A99D. Ten survivors, seven hungry and nine thirsty at the last sample. The three distinct predation victims were Raptor 17 at 14.04 s, Compy 26 at 403.01 s and Pachy 29 at 579.47 s, using first observed death times. The file cannot identify attacker or count repeated calls against one victim.

| Species and host ID | Episodes | Longest seconds | Flagged observations by activity |
| --- | ---: | ---: | --- |
| Raptor 17 | 0 | 0 | None |
| Raptor 18 | 2 | 9 | Roam 8 |
| Raptor 19 | 0 | 0 | None |
| Iguanodon 20 | 3 | 12 | Drink 2, Roam 12 |
| Parasaurolophus 21 | 5 | 48.1 | Roam 69 |
| TRex 22 | 31 | 13 | Drink 64 |
| Compy 23 | 7 | 506.4 | Roam 467, Graze 276, Drink 243 |
| Compy 24 | 9 | 304.2 | Roam 368, Graze 172, Flee 5, Drink 144 |
| Compy 25 | 4 | 323.8 | Roam 335, Graze 163, Drink 125 |
| Compy 26 | 4 | 20 | Roam 19, Flee 1, Graze 7 |
| Compy 27 | 7 | 674.9 | Follow 502, Roam 42, Graze 273, Drink 273 |
| Pachy 28 | 0 | 0 | None |
| Pachy 29 | 1 | 9 | Roam 5 |

Of 73 episodes and 3,575 flagged observations, 3,388 flagged observations belonged to the four surviving Compys. All four finished at hunger and thirst 1.000. Compy 27's longest episode first flagged at 77.15 s and last flagged at 747.02 s. Its elapsed timer includes the five-second detection interval. Switching goals did not reliably end the stalls. Check next-run position and intended heading before attributing a cause.

TRex 22 reported Drink in 1,131 of 1,197 samples without a thirst reset. Raptor 19 had 1,093 consecutive Hunt samples, Pachy 28 had 1,091 consecutive Flee samples and Raptor 18 recorded 619 consecutive Rest samples. These are sampled states, not proof of a specific pairing, uninterrupted motion, or a shelter. All three finished at both caps. Review target and goal continuity alongside movement in the next recording.

The five-second walking threshold and suppression of stationary meals, rest and cover are deliberate recorder choices. Sustained hunting can refresh escape by design. The observed durations, loss of need relief and stall causes are unverified gameplay concerns. This run cannot assign north/south banks or prove any river collision. No behavior, scene or build changes were made.

## Positional night −1719103292 | isolated movement fixes

CrewPreview from 23:34:14 UTC is the unchanged running baseline. Source changes are limited to ForestHabitat.cs and Wildlife.cs. The local stride now checks controller height, radius and skin. A submerged stride compares actual supporting heights at successive samples no more than 5 cm apart. Each must rise until clear of water, then stay out. Flat, descending, unsupported, obstructed or too-steep recovery fails. A dry start still obeys the depth cutoff. While turning near water, hold until aligned and move only along the checked direction and distance. No player, network or slope policy changes.

- Compy 23 at (−16.436, −0.956, 65.193). The reconstructed south bank supports the root at y≈−0.9793. Even the best first uphill sample of an ordinary 0.82 m stride falls below −0.92. All 360 one-degree bearings failed both original stride lengths. In the trace the preceding Roam goal was (−16.138, 66.045). The later drinking goal (−16, 63.875) is inland. The recorded position never identifies the actual failed collider.
- Compy 24 at (−43.856, 0.603, 20.287). Terrain y≈0.587 and normal y≈0.990. Approved playable redwood 032 has lower capsule sphere centre (−45.117, 4.082, 18.164), radius 3.432. The original generic probe was 1.192 m tall at the top versus a 0.432 m body. Reconstructed original standing clearance fails 360 normal first steps, while terrain alone passes all 360. The smallest predicted overlap is under 1 mm. Confirm contact in Unity before calling this the sole cause.
- Compy 26 at (−26.171, 3.812, 22.195). The south terrain triangle has normal y≈0.690 (46.41°). Both normal stride spacings fail all 360 bearings against 0.788. The test-only mesh scan along +Z finds the first walkable sample after 2.25 m at (−26.171, 1.561, 24.445), slope 33.53°, total descent 2.196 m. This establishes ground geometry only. A separate proposal would first verify a supported, obstacle-free monotonic downhill path to a legal landing, then use short controller-limited steps while rechecking support. Abort on a cliff, obstacle, water, ascent or loss of landing. Never relax ordinary uphill entry or teleport. Pending approval.

Offline checks in Tools/Ecosystem/test_escape_stride.py reconstruct the old failures and compare escape proposals. Tools/Ecosystem/OfflineStubs.cs and WildlifeTests.cs run current CanStep plus timed turns and consumption against isolated local planes and the lower sphere. 631 assertions passed including normal and fast exits, no deeper step, mid-step dip, obstacle, missing ground, tall body, and both measured poses reaching consumption at four rates. These checks do not run Unity physics.

For a future coordinated package check, add a development-only pose fixture to the existing host check. After starting a fresh night, isolate the animals, place live Compys exactly with disabled controllers, re-enable and sync transforms. Compensate for the existing Place helper's 0.08 m offset. Face #23 initially downhill and #24 toward the escape route. Force only starting needs, verify real habitat destinations, log ground and blocking identities, then observe normal updates and require positive displacement, no deeper movement and completed consumption. Include blocked and downhill controls. The developer spawn path raycasts from above and is unsuitable for exact under-canopy positions.

## Completed positional baseline and packaged replay | December 13

**CrewPreview baseline before fixes.** Build 23:34:14 UTC, seed −1719103292, host PASS 23:55:51 UTC. FullNight.log verifies 1,200.0 s and two predation deaths. CSV SHA-256 0C4046E6A8659CADD5A6218DF0B4BC9DCD38904E7F6E854446488BA962DE2677. The 15,561 rows cover 1,197 complete frames through t=1199.04. Raptor 17 first recorded dead at 170.41 s, Pachy 29 at 187.44 s. Eleven survived, ten hungry and nine thirsty by the configured thresholds. No attacker is assigned from proximity.

| ID and species | Episodes | Longest s | Flagged samples with zero / chosen heading | River side during flags |
| --- | ---: | ---: | ---: | --- |
| 17 Raptor | 0 | 0 | 0 / 0 | — |
| 18 Raptor | 21 | 81.2 | 111 / 171 | North |
| 19 Raptor | 6 | 13.0 | 0 / 21 | 20 north, 1 south |
| 20 Iguanodon | 59 | 67.2 | 0 / 300 | North |
| 21 Parasaurolophus | 19 | 185.5 | 181 / 43 | North |
| 22 TRex | 26 | 189.5 | 0 / 472 | South |
| 23 Compy | 6 | 570.5 | 1,041 / 0 | South |
| 24 Compy | 2 | 1,138.9 | 1,159 / 0 | South |
| 25 Compy | 0 | 0 | 0 / 0 | — |
| 26 Compy | 6 | 485.3 | 820 / 0 | South |
| 27 Compy | 3 | 513.3 | 771 / 0 | South |
| 28 Pachy | 4 | 196.5 | 210 / 55 | North |
| 29 Pachy | 0 | 0 | 0 / 0 | — |

Across 152 episodes there were 5,355 flagged observations. Zero cached steering accounted for 4,293, including all 3,791 Compy flags. The remaining 1,062 had a selected direction. A zero vector means no accepted stride at the sampled steering update. A nonzero vector does not prove translation or identify which collider prevented movement. The five-second timer resets on idle and cover, so one fixed position can produce several episodes.

**Goal checks.** All 3,830 Drink goals were on the current side and 0.45 m inland within 0.001 m of the reconstructed shoreline offset. All 1,927 Graze, 225 Feed, 47 Hunt and 120 Follow goals were same-side. Opposite-side goals occurred in 1,326 Roam and one Flee samples. Roam and flight use local headings without destination bank filtering. No evidence those choices alone caused the stalls. #19 switched sides near the eastern crossing. Endpoints do not prove the traversed path.

**Direct observations and remaining investigations**

- #23 fixed from 127.31 s at the original bank pose, #24 from 29.06 s at the redwood, #26 from 357.86 s on the steep terrain, #27 from 420.01 s at (−112.383, −0.977, 65.698), about 0.85 m beyond the south waterline. #23 and #24 changed goals hundreds of times. Their clearance issue is distinct from target selection.
- #22 spent 1,137 samples in Drink without a thirst reset. Of 472 flags, 432 were at (−57.481, 0.03, 47.618), about 0.78 m in XZ from the fallen #17 root. All flags were at least 16.1 m inland along Z. #20 also recorded 300 nonzero-heading flags, 245 in Graze, including a fixed pose at (−42.915, 0.03, 80.717) with changing headings. Instrument actual controller displacement, contact identity, facing and steering rejection. If a checked heading cannot advance the controller, penalize that heading briefly and try an alternate tangent. Keep carcass collision and claim rules.
- #21 and #28 were both flagged for the final 181 samples at (21.165, 1.744, 78.377) and (21.274, 0.608, 77.357). XZ centre spacing 1.026 m versus summed radii 1.132 m. Different root heights and nearby rocks mean projected overlap cannot establish contact. Test one actor at a time and together. Consider brief yielding only if reciprocal blocking is confirmed.
- #18 reported Feed on #29 in 209 observations, including 119 stall flags in Feed. Compare goal distance and reachable carcass hull, keeping line-of-sight and claim validation. No change proposed to attack damage or meal value.

**Separate fixed-pose WildlifePreview check.** Only WildlifeCheck.cs was extended in the existing stride-only branch after the movement fixes. The lead reported PASS at 23:49:47 UTC. Builds/WildlifePreview/Stride.log confirms #23 selected Drink (−16, −0.4706, 63.8748), moved 0.914 m, gained 0.3543 m of supporting height and finished in Rest. #24 selected Graze (−44.404, 0.2957, 22.9379), moved 2.038 m and finished in Rest. Direct controller tests also passed #23, #24 and #27. The new AI cases isolate other actors, stage needs and +Z facing and require stationary consumption and relief. No full-night run with these fixes has been established here. The #26 downhill proposal is separate and remains unimplemented.
