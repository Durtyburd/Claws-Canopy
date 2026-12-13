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
