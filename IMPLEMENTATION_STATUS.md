# Implementation evidence

Working title only: Claw & Canopy. Updated December 13, 2026.

## Latest playable package

Windows forest development build succeeded at **17:01:08 UTC**, including supplied soldier locomotion and the supplied raptor mesh on the working animated/articulated rig. Launch `Builds/RecoveryPrototype/Play Prototype.lnk` normally or `Play Prototype Dev.lnk` with `-csdev`. `BUILD_INFO.txt` records scene/build time. The explicit packaged `-csdev -cs-model-check` passed at **17:01:35 UTC**, starting a real host/night, checking model material/Animator startup, capturing live models and checking articulated raptor death. This is separate from keyboard or remote co-op verification. See `Docs/SuppliedModelIntegration.md`.

The standalone detects Keyboard and Mouse with focus. Automated synthetic F5/flashlight keystrokes did not visibly toggle the controls, so **standalone keyboard verification remains inconclusive**. Host API flight/spawn checks passed. Double-Space keyboard timing and real remote-client inputs still need a direct play check.

## Verified gameplay and map

- Host recovery smoke passed at 06:55:26 UTC: spawn, night start, sight/cover/memory, developer flight toggle and corpse spawn, truck motion, kill, hook, secure, delivery and duplicate receipt rejection.
- Forest route samples have solid support and an unloaded truck envelope; the Rigidbody truck physically crossed both bridges. Full loaded turns and large-body bridge towing remain open.
- Forest scene uses existing trees, ferns, rocks, building/timber prefabs and supplied truck visuals. Two static wreck shelters have authored low-clearance collision.
- Ground uses original terrain grass/soil textures and its landforms as references, plus graded dirt routes, wheel tracks, grass seams, authored fern-concealment groups, raised redwood crowns, distant rock accents and warm landmark fills. Original terrain and source scenes remain intact. This is an initial map slice, not a finished full-size open world.
- The visibility meter is implemented. It represents posture/grass/light exposure; solid cover is checked separately by AI.
- An inspected standalone game capture is saved in `updates/2026-12-13_07-14-03-205_UTC_standalone-forest.png`. Model-only previews are in `Docs/ArtPreviews`, separate from game captures.
- All seven GLBs import as Unity GameObjects with supported material slots. This proves import, not deformation, animation or ragdoll readiness. See `Docs/ModelImportReport.md`.

## Current limits and next slice

Supplied soldier/raptor model integration is now a first playable pass. Host recovery passed at 15:27:36 UTC and the full small-cargo loop passed at 15:30:34 UTC with the supplied raptor. Claw/neck weighting, foot contact, player crouch/seated poses, player ragdolls and remote animation remain open. The user confirmed a 1.8 m human scale reference and human-height movie-style raptor; shared species-scale profiles now drive player/raptor/iguanodon authoring, fitted spawn clearance and large tow spacing. Other species currently have art comparisons only; Compy art is pending. The user-supplied redwood concept is saved under `Docs/ArtReferences` and recorded in `Docs/ArtDirection.md`.

Existing package Velociraptor/Iguanodon targets now have a first articulated corpse setup: 14 limited-joint child bodies plus the cargo anchor. Host handoff, bounded settling and joint-gap checks for both sizes passed at 08:16:58 UTC, together with small secure/delivery. Secured cargo preserves fallen orientation and seats physical COM on the bed. Forest starts use terrain/clearance-checked markers in clearings rather than stationary targets in the road. The complete small-cargo loaded loop passed at 08:19:13 UTC: both bridges, turns, root/limb following and one delivery. Remote poses, large towing, moving-animation death and snags remain unverified. See `Docs/RagdollPrototype.md`.

Remaining non-supplied roster conversions, creature art polish, player ragdolls/downed/dead/spectating/revival, swimming, truck self-recovery, AI hearing/proximity voice, Compy carrying, full shop/upgrades/contracts, persistence and Steam joining remain pending. Current expiry/reset behavior is the prototype rule in `PROTOTYPE_GUIDE.md`, not the full confirmed design.

`Docs/ForestPerformance.md` is a saved-scene geometry/light inventory, not an FPS/GPU-memory benchmark. Packaged 1–4 player performance, long sessions, reconnects and all cargo sizes remain unverified.

Confirmed gameplay answers live in `Docs/DesignDecisions.md`; the detailed roadmap is `Docs/Roadmap.html`. The Command Prompt monitor uses `Tools/Build/WatchProgress.cmd` and shows actual project result files/build freshness. First milestone `edba5e5` and landscape milestone `ef14889` were pushed on `working_dinosaurs`.

## Faster milestone verification — December 13

Tools/Build/RunCheckpoint.cmd scale passed end to end at 16:18 UTC: compilation, scale assets, visual generation, hunt placement, pose inspection, host recovery, loaded loop, Windows build and packaged probe. A shorter package-only rerun passed at 16:21 UTC after fixing capture staging with Mirror ServerTeleport. Latest inspected standalone captures show the supplied raptor and crew fixture, then articulated death; the fixture is not a remote player. Ordinary editing remains incremental; full compilation checkpoints belong at milestones. See Docs/BuildAutomation.md. Large towing, remote clients, player ragdolls and final art remain open.

## Current supplied roster and forest border

The six accepted supplied models are included in the 17:01 UTC Windows checkpoint: player, truck and four dinosaur targets with named F5 spawn options. The supplied camp was rejected and its compound removed; authoring is disabled and its original GLB remains preserved. The 17:01:35 packaged assets probe passed model/animation startup and articulated death for each dinosaur, checked camp absence and verified persistent perimeter meshes without new collision or lights. Actual screenshots were inspected. Iguanodon running foot/claw deformation remains visibly unresolved, so full art acceptance is open.

The visual forest perimeter has three irregular rows of tall trees plus low jungle silhouettes, matte materials, raised redwood crowns and bounded combined mesh sectors. It is an initial border blockout, not final jungle art or a playable boundary. The saved scene inventory is 858 renderers, 196,912 instance triangles, 332 colliders, eight lights and one shadow-casting light; this is not an FPS benchmark. The coordinator taskboard is Docs/PROJECT_TRACKER.md.
