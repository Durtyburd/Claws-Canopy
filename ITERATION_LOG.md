# Iteration log

## River outcrop and west recovery route - December 14

- Lowered one rock_4a instance at X 38.236893, Z 78.6842 by 18 cm. The saved scene and DressRiverBend use the same placement. All other outcrops keep their transforms and random sequence.
- Six staged thirsty Raptors drank after the change. None did at the original height in 29 seconds. The two full-night comparisons improved local escape but still showed pacing and different outcomes elsewhere. See Tools/Ecosystem/RockNightResults.md.
- The forest smoke test now stages a live Raptor in existing grass after the random roster left the test without an ambush subject. The 10:42 UTC run measured 0.737 m of stalking. Both bridge crossings passed.
- Two west gap tests lost the grip with the fallen Raptor in uncontrolled orientations. The lengthwise setup preserves the articulated pose and rotates the assembly once before pulling. The load crossed X -53 in 247 physics ticks with zero reported blocked ticks, followed by successful release, reacquisition, timeout and delivery. The same distance and timing limits apply. Check limb contacts and an open-lane control before changing grip physics.

## Timber crossings - December 13 evening

- The empty route and loaded recovery passed on both trestles, including exactly one delivery credit. The final art pass added outboard sills and corrected the emission flag without changing deck or rail collision.
- The first repeat bake invalidated a child renderer during iteration. The builder now collects both crossings before replacing their children. Rebuilding the existing spans passed.
- A check of the saved forest found one truck model, two trestles and four rail boxes. The rails change the approach for wildlife at the east bridge. Retest from an unobstructed approach, not the old trapped pose.

## Crew truck - December 13 evening

- Removed both decorative tow trucks and their 12 collision shapes. The shared truck is the only one. The import tool no longer generates wrecks.
- Steering now uses separate throttle and steering axes, yaw damping and stronger low-speed control. Entering aligns the cab view. F toggles the truck lights while driving. A rear mirror appears during reverse.
- Empty and loaded forest checks passed before removing the decorative trucks. The single-truck 1080p Windows check passed with 0.97 m stopping distance from 5.58 m/s, both turn directions, free look and exit. Remote camera timing remains unverified.

## Supplied models â€” December 13

- Worked: soldier locomotion and supplied raptor skin share the existing authoritative roots; pose, host recovery, loaded loop and packaged model/ragdoll checks passed.
- Failed: fitting measured snapshot scale twice; initial reference sizing used width as length; fine-joint anatomy and side mixing distorted the transferred skin; a dirty original scene paused packaging.
- Adjustment: correct the fit axes/scale, use coarse anatomically matched influences, review side poses as well as numbers, preserve both disk/open scene snapshots before saving, and keep packaged checks opt-in.

## Jointed corpses and loaded route â€” December 13

- Worked: both-size settling/joint checks and small recovery passed; the loaded loop crossed both bridges, kept every limb with the truck and delivered once.
- Failed: overview exposed deferred ground omission; stationary yard actors blocked the road; the first route controller hit a rock; feet-origin placement lifted collapsed cargo.
- Adjustment: use ForwardOnly ground rendering, checked clearing starts, corner braking, physical COM and preserved fallen pose. Keep remote/large towing/player coverage separate from the passed host proof.

## Animated creature recovery â€” December 13

- Worked: existing animated rigs retain network/cargo ownership; sampled-pose fit and compound hull build passed, followed by host death/recovery/bridge smoke and a refreshed Windows package.
- Failed: animation-wide renderer bounds caused poor fit; the old test also assumed the root was the new hull's center of mass. Review found an unchecked uniform bone-scale assumption.
- Adjustment: bake idle skin vertices, stage recovery from actual COM, reject nonuniform scales, and keep settling/dragging/remote animation tests open. Compound collision is not articulated ragdoll completion.

Purpose: learn quickly from actual results. Add at most three short bullets per meaningful checkpoint: worked, failed, next adjustment. Spend roughly a minute or less; do not log routine tool calls or duplicate the roadmap. Append outcomes when known, including corrections to earlier conclusions.

## Forest generation and updated package â€” December 13

- Worked: latest Windows BuildReport succeeded; saved forest scene generated with road loop, river, two bridges and collidable redwoods.
- Failed: launcher timestamp understated build freshness; initial route check also misclassified a live target as permanent terrain.
- Adjustment: inspect BuildReport and packaged gameplay assembly; isolate hunt colliders during road checks and restore them before recovery assertions.

## Redwood landscape and supplied visual integration â€” December 13

- Worked: all seven GLBs imported; original terrain layers/landforms inspected; graded dirt-road and grass shading, fern hide patches, redwood crowns, landmark lighting and supplied truck visuals built. Host bridge/recovery checks passed at 06:55 UTC; Windows package succeeded at 06:57 UTC.
- Failed: the first truck material looked nearly black at night; automated standalone keystrokes did not visibly toggle the flashlight, so keyboard verification remains open. Unity logs sanitize the product folder to `Claw _ Canopy`.
- Adjustment: keep source assets intact, use a matte material derivative, add one development startup input diagnostic, and distinguish terrain/asset counts from measured frame rate and API tests from real input tests.

## First recovery slice â€” verification in progress

- Worked: isolated scene/prefab generation, Unity compilation/Mirror weaving and a first Windows package succeeded; focused economic invariants passed outside Unity Test Runner.
- Failed: host recovery smoke did not verify delivery. Its earlier reporting overwrote the first failure with a misleading duplicate-receipt error; a successful command dispatch was also labeled PASS before the play check finished.
- Adjustment: preserve the first failed assertion, distinguish dispatched/running/passed checks, and finish the real host loop before claiming the slice works or expanding it.

## Creature intake

- Worked: original model files preserved and copies hash-checked; binary inspection exposed rig/animation gaps early.
- Failed: joint counts alone were initially too easy to interpret as readiness; the iguanodon has humanoid-style rig risks, while new Parasaurolophus/T-Rex sources have no rigs.
- Adjustment: record structural findings separately from visual deformation/animation/ragdoll acceptance; prove one creature end to end before roster-wide conversion.

## Unity connection

- Worked: reused Claude's existing official relay, installed its matching project bridge, registered the project-scoped Codex server and verified a console read through MCP.
- Failed: sandbox probes returned empty tools or timed out while the identical outside-sandbox probe succeeded.
- Adjustment: test local IPC outside the sandbox when authorized; distinguish configured, discovered and actually callable tools. Avoid adding a second Unity bridge unnecessarily.

## Scale and checkpoint automation â€” December 13

- Worked: one-command scale pipeline passed; host recovery, loaded route, rebuilt EXE and packaged model/ragdoll probe passed. Targeted package-only rerun completed in about 35 seconds.
- Failed: unchanged-script requests lacked completion callbacks; legacy preview re-cloning lost skin poses, and raw host teleport produced wrongly framed captures.
- Adjustment: reserve explicit full compilation for milestones, use short profiles after relevant checks, snapshot preview skins and clear network interpolation when staging captures; inspect images separately from script PASS.

## Supplied roster, coordinator and visual border â€” December 13

- Worked: six accepted models now have prototype gameplay use; distinct network definitions, four-species pose/startup/death checks, forest recovery, rebuilt Windows player and camp-exclusion/border-persistence probe passed. Coordinator taskboard separates imported, integrated, tested, packaged and art acceptance.
- Failed: import status understated missing scene integration; material conversion lost glTF textures, named L/R axes were unsafe, Unity fake-null skipped a camp collider, and shiny border materials looked artificial. Iguanodon running feet still deform.
- Adjustment: canonical regeneration reapplies supplied skins, preserve source shader contracts, derive limb sides from posed joints, inspect actual screenshots separately from numerical PASS, and keep unresolved art work open. Rejected camp is preserved as source and excluded from play.

## 2026-12-13 â€” Supplied forest
- Worked â€” Windows environment check and host route/recovery passed with instanced redwoods and ferns.
- Failed visually â€” bright grass, flat roads, repeated trunks and a pink object remain visible.
- Adjustment â€” review grass palette, lighting, edge variation and materials before expanding coverage.

## Forest review workflow, 2026-12-13
- Worked - fixed captures matched a second reviewer's location for the pink object.
- Failed - passing host checks hid serious art problems.
- Adjustment - review the same trail against the reference sheet before expanding coverage.

## West spur and rainwater, 2026-12-13
- Worked — a fixed physics walk caught a snagged raptor and confirmed the wider log gap still stops the truck.
- Failed — a flat support on a separate scene root masked the graded bed.
- Adjustment — probe the highest solid contact at the rim and centre in the packaged game.

## Logging loop understory, 2026-12-13
- Worked — placing plants from the actual road contact kept both worn tracks visible.
- Failed — one clearance rule for every plant left bare rings around timber.
- Adjustment — reserve the wide setback for tall cover and keep leaf clusters on level soil.

## Northern ridge, 2026-12-13
- Worked — steering the actual truck over the crest verified more than checking road samples alone.
- Failed — straight road bounds leave broad gaps when used to scatter trees on a bend.
- Adjustment — position framing trunks relative to the same curve used by the surface and tyre tracks.

### Orbital launch, 2026-12-13
- Worked — a second hunt exercised the lethal pad without sacrificing the pilot used for the boarding check.
- Failed — an initial compile missed the new player partial and an editor test tried to read an internal timer.
- Adjusted — grouped boarding in PrototypePlayer and exposed a read-only warning flag for tests.

### Loaded route, 2026-12-13
- Worked — a loaded run exposed the stale straight-line steering through the new ridge.
- Failed — checking the cargo object in the same frame as the transaction confused receipt time with end-of-frame destruction.
- Adjusted — steer with the authored road curve and check both the receipt and physical removal after frame end.

### River and torch, 2026-12-13
- Worked — sourcing the bank edges from the ground collider preserved the actual terrain height.
- Failed — the initial orbital capture showed default Unity materials rendering pink in Windows.
- Adjusted — use explicit URP materials, inspect the packaged build and retain matched off/on views.

### Pause layout, 2026-12-13
- Worked — the same forest view in three interactive previews made the preferred direction clear.
- Failed — the first stacked title pushed the quota meter into the footer.
- Adjusted — keep the two-line heading and reserve separate rows for quota and keys.


## December 13 - Wildlife

- Worked well. A separate Windows preview tested wildlife before updating the dev build.
- Problem. Foliage obscured the Pachy capture and the crew camera missed the fall.
- Next time, check camera sight lines and frame the moving pelvis before capture.

## December 13 Â· Wildlife animation
- Windows host passed animal and crew falls plus meal pose checks.
- The initial inspection missed the crew body. Neck0 rotation also displaced the next physics anchor.
- Reframed the inspection and shifted bending to Neck1. See Docs/animatorHandoff.md for isolated verification and build scope.

### 2026-12-13 Â· HUD and session menus

- Worked â€” editor and development player C# response files compiled with the new views.
- Failed â€” the two flight hints shared four vertical pixels in the layout check.
- Adjusted â€” shortened the first label rectangle. Sampled layouts now pass at 720p and 1080p. See [HUD handoff](Docs/hudHandoff.md) for pending live checks.

## December 13 - Paired wildlife preview

- Two local Windows processes verified the same salvage progression.
- A dirty scene flag blocked the build. Two identical snapshots confirmed no serialized differences. Keep temporary rig objects in preview scenes from creation.

## December 13 - Hatch exit

Teleporting to the truck skipped the spawn path. The HUD check now walks out after deployment and from every chair with the action cooldown still set. Both resolutions passed.

## 2026-12-13 â€” Field keyboard bindings
- Worked â€” 272 isolated layout cases passed and Roslyn reported zero errors across 86 sources.
- Gap â€” The orbital deploy sign still showed N. Live input and disk persistence remain unverified.
- Adjustment â€” Exposed local labels to HUD and handed sign review and packaged checks to Lead.

## December 13 - Crew preview

- Worked. Two resolutions showed a clear road after shifting the driver camera in truck space. Six packaged multiplayer cases passed.
- Failed. Solo hatch walks missed a doubled remote pose in the previous package.
- Change. Preserve compression history across crew transfers and run paired exits before release.

## December 13 - Controls and reconnect

- Passed host loss and fresh-host reconnect. Delayed pose sampling confirmed the same seat coordinates on both peers.
- The local keyboard lacked five long numpad names. Sampling real distinct key labels worked.
- A matching HUD string can still clip at the edge of the screen. Compare the full sign at identical camera poses.

2026-12-13 | A passing key label check still cropped LAUNCH. Wait for the seat camera, match both poses and check projected corners. All four replacement frames passed visual review.

2026-12-13 | Record feet and intended heading during stalls. Replaying three exact poses isolated geometry from AI decisions in seconds. Keep separate checks for each.

2026-12-13 | Match host and observer by predator ID, prey ID and cargo identity. A generic feeding flag could have matched unrelated animals. Review footage even when reset tests pass.

2026-12-14 UTC | Flat ground can still return steep hits. InspectWildlifeGround.json found 360/360 high-origin rays hitting the gate rock at 26 and pocket log at 27 before the terrain in seed -1539486963. Recheck body clearance independently.

2026-12-14 UTC | A complete replay reached walkable ground after 0.700 and 0.150 m. Check actual displacement since a valid steering ray alone did not guarantee escape.

2026-12-14 UTC | A 360-bearing probe found rock exits that nine steering directions missed. Replay actual starts, goal changes and both avoidance preferences before accepting geometry.

2026-12-14 UTC | A staged carcass relocation failed before AI selection because the Transform stayed at the old position. Verify both Transform and Rigidbody after moving a frozen hierarchy. All four isolated cases passed on rerun.

## December 13 - recovery and animal attention

- A joint-distance pass missed badly stretched skin. Measure rendered triangle edges too, under both pull directions, and inspect the frames. Use a lit test floor to avoid error-pink inspection backgrounds.
- Read gaze after LateUpdate. A sample between clip restoration and the final pose can miss the entire turn.

## December 14 â€” Guest pickup through payment

- Worked twice from a loose Raptor to one $90 payout with mapped guest controls. Holding Drag during a separate switch check preserved the launch prompt.
- The truck hid about 68% of one secured Raptor silhouette in the inspection view.
- Added matched camera controls to separate shell occlusion from cargo deformation. Leave placement unchanged until supported fit is demonstrated.

## December 14 â€” Interrupted recovery

- A nearby Raptor stalked during a paid return. A separate host recovered the truck claim after a guest left mid-reel.
- Offline tests reproduced stale drop advice after the original hand claim disappeared.
- The HUD now asks for release and fresh aim when that claim is lost or replaced. Input and ownership checks are unchanged.
