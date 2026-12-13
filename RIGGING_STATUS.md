# Creature and player rigging status

Audit date: 2026-12-12 (local project date). Owner: Creature Technical Art, Rigging & Animation (`creature_rigging_animation`).

## Scope and evidence limits

Latest December 13 roster checkpoint: supplied raptor, iguanodon, Parasaurolophus and T. rex mesh derivatives now use animated package rigs, each with 14 articulated child bodies plus cargo anchor. Source-specific sampled-pose validation and the 17:01:35 UTC packaged startup/death probe passed. This is prototype coverage, not final rig quality: iguanodon run feet/claws visibly distort; T. rex posture and general foot contact remain open. Players still do not have ragdolls. See Docs/SuppliedModelIntegration.md and Docs/PROJECT_TRACKER.md. The intake below is historical source inspection.

Latest supplied-model checkpoint: the soldier has in-place locomotion on the prototype player; the supplied raptor mesh is reweighted to the working animated/articulated rig. Original GLBs are unchanged. Host recovery, loaded loop and a real Windows model/ragdoll probe passed December 13 at 15:27 / 15:30 / 15:40 UTC. This is not a repair of the supplied raptor skeleton or completion of player ragdolls. See `Docs/SuppliedModelIntegration.md`.

December 13 prototype update: existing package Velociraptor/Iguanodon targets now have 14 articulated child bodies plus the original cargo anchor. Both-size handoff/settling/joint-gap checks and small secure/delivery smoke passed at 08:16:58 UTC. Truck-relative fallen pose and COM-based bed placement preserve collapse. Large towing, remote bones, snags, visual anatomy and all player/other species acceptance are open. See `Docs/RagdollPrototype.md`.

The user wants ragdoll physics for **all gameplay mobs and player characters**. The original two package-rig prototypes alone did not establish coverage for supplied replacements; use the latest named-asset evidence above. Players and the remaining roster still need explicit acceptance. The structural intake below predates these jointed prototypes.

This intake read the supplied GLB JSON and binary skin-weight/accessor data, hierarchy links, inverse-bind-matrix counts, animation channels/times, and current species-prefab script references. No mesh, skeleton, animation, prefab or source GLB was edited. No visual deformation, animation playback, joint fit, Unity GLB rendering, or physical ragdoll behavior was validated by this audit. **Normalized skin weights and plausible bone counts do not prove a usable rig.**

Project copies of `raptor.glb`, `iguanodon model.glb`, and `soldier character 3d model.glb` match their corresponding Downloads originals by SHA-256. Preserve those source files unchanged; save repaired working files and exports separately with a documented mapping back to source.

## Supplied model intake

| Asset | Structural evidence | Classification before visual inspection |
|---|---|---|
| `Assets/Art/ImportedModels/raptor.glb` | One skin, 58 joints, 4,988 accessor vertices, no animation clips | Existing rig is an **unverified repair candidate**; anatomy and bone mapping need visual audit |
| `Assets/Art/ImportedModels/iguanodon model.glb` | One skin, 46 weighted joints within 82 nodes, 4,327 accessor vertices, no clips | **High-risk rig compatibility**; likely needs substantial creature-specific rig work, pending anatomy inspection |
| `Assets/Art/ImportedModels/soldier character 3d model.glb` | One skin, 67 joints, 3,504 accessor vertices, nine clips | Humanoid-like naming offers a mapping starting point; **retargeting, deformation and ragdoll suitability remain unverified** |

For each of these assets, the inspected `JOINTS_0` and `WEIGHTS_0` attributes are present. Joint indices fall inside the corresponding skin's joint range; inverse-bind-matrix counts equal joint counts; no zero-weight vertices or non-finite weight components were found. Weight sums are approximately 1 (roughly 0.99999990–1.00000006). These are limited numerical checks, not a complete glTF conformance check or proof of correct bind poses.

### Raptor

- Hierarchy starts at `Armature -> tripo::Root` and contains chains named `tripo::Spine_0` through `Spine_5`, `tripo::Head_0` through `Head_4`, and `tripo::Tail_0`/`Tail_1`.
- Most other joints use generic `bone_N` names. Those names do not identify left/right leg chains, ankle axes, forelimbs, or hook locations reliably enough for automatic anatomical ragdoll generation.
- All skin joints connect under one joint ancestor. No non-unit node scales were reported in the JSON scale properties; matrix/orientation suitability still needs assessment.
- No clips exist. Establish locomotion and attack motion rather than assuming the model can immediately replace the animated legacy raptor.
- Next gate: view skeleton against geometry, map actual limb/neck/tail joints, test extreme poses, then decide whether repair or re-rigging is cheaper and cleaner.

### Iguanodon

- Names include `BoneRoot`, `Hip`, `Pelvis`, `Waist`, `Spine01`, `Spine02`, `Head`, left/right thighs, calves and feet, clavicles, upper arms, forearms, hands and many finger joints.
- No named tail chain or jaw appears anywhere in the audited node names. Their absence does not prove no vertices could be moved there, but it is a serious warning for a dinosaur needing a long tail, species-specific posture and jaw attacks.
- The skin-joint list alone appears to have multiple roots. Full hierarchy inspection shows connections through non-weighted helpers such as `Hip`, neck twist bones and intermediate finger bones; this **does not establish a disconnected or invalid skeleton**.
- Some helpers are not weighted joints. Preserve them during export/hierarchy decisions until their deformation/retargeting role is understood; do not delete them merely because they are absent from the skin list.
- No clips exist. A humanoid-style arm/finger rig cannot be assumed suitable for the creature's stance and movement. Prefer a clean creature-specific rig if the current hierarchy cannot provide stable torso, neck, tail, forelimb and hindlimb deformation.
- Next gate: inspect mesh anatomy and bind pose, locate the tail/jaw vertices and their assigned weights, verify hip/shoulder pivots and ground contact, then classify repair versus full re-rig.

### Soldier/player

- Weighted hierarchy has a single `Hips` root, then `Spine`, `Chest`, `UpperChest`, `Neck`, `Head`, shoulders/arms/hands/fingers and upper/lower legs/feet/toes. Eye and neck-twist joints are included.
- Nine supplied clips: `shoot` (~9.04s), `run` (1.25s), `dance_05` (2.88s), `walk` (2.33s), `sit` (7.17s), `box_02` (2.79s), `fire` (1.5s), `defeat_03` (5.54s), `angry_01` (3.5s).
- Each clip contains 201 channels affecting translation, rotation and scale. Check root translation and animated scaling before choosing in-place movement or retargeting; names alone do not establish what a clip looks like or whether it loops.
- Small non-unit scale deviations occur (on the order of floating-point precision, with maximum observed named-leg deviations around 0.000005). Do not label these as broken scaling without visual/export tests.
- Missing gameplay coverage to author or adapt includes crouch/crawl/slide, enter/exit/drive, revive, downed state, carrying/using hook, and transitions to/from ragdoll. Supplied clips must be inspected before deciding what can be reused.

## Installed-tool check

Blender was not found via PATH or the checked standard locations (`C:/Program Files/Blender Foundation`, `C:/Program Files/Blender`, and the corresponding user-local Programs location). This is not an exhaustive machine-wide search and does not prove a portable installation is absent. No software was installed or changed.

Available structural inspection uses Python and direct GLB parsing. The project has Unity 6000.3.11f1 available. A model importer/rendering path and appropriate DCC tool access must be verified before claiming rig repair or animation authoring capability. If a required tool is unavailable, record a concrete dependency instead of manufacturing a "rigged" result from metadata.

## Full gameplay coverage register

Statuses below are **pending rig/ragdoll verification**. Existing prefabs may inherit renderers and skeletons from source prefabs; a missing inline `SkinnedMeshRenderer` block in a variant is not evidence that the instantiated model lacks one.

| Gameplay category | Current project entry | Required rig/ragdoll work |
|---|---|---|
| Generic dinosaur / Stegosaurus | `Assets/In-use Assets/DinoVariants/Stegosaurus_G.prefab`; `EnemyAI` | Audit inherited skeleton; body/legs/tail plates collision policy; death/cargo conversion |
| Pack raptor | `.../Velociraptor_New.prefab`; `RaptorAI` + `RaptorPack`; supplied replacement raptor | Repair/map replacement rig, author minimum clips, contact timing, jointed death and hauling |
| T-Rex | `.../Trex_New.prefab`; `TRexAI` | Large mass distribution, neck/jaw/tail, bite/stomp timing, large-body towing limits |
| Pteranodon | `.../Pteranodon.prefab`; `PteranodonAI` | Wing/neck joint policy, safe flight-to-physics, release carried player on death, grounded cargo behavior |
| Nest guardian | `.../Parasaurolophus.prefab`; `ParasaurolophusAI` | Neck/head/leg/tail mapping, nest-defense attacks, body recovery |
| Pachycephalosaurus | `.../Pachycephalosaurus.prefab`; `PachycephalosaurusAI` | Charge impact, head/neck limits, knockback reaction, death-to-cargo |
| Iguanodon | `.../Iguanodon Variant.prefab`; `IguanodonAI`; supplied replacement iguanodon | Creature rig audit/replacement, flee/stalk/attack clips, jointed cargo |
| Player (prototype, solo and online crew) | `Assets/Prefabs/Prototype/Player.prefab`; supplied soldier | Full-body rendering/rig mapping, impact/downed/death ragdolls, low movement, revive and spectate transitions |
| Legacy/online player integration | `Assets/Prefabs/Online Player.prefab`; customized StarterAssets PlayerCapsule | Audit active use before migration; synchronize controller/Animator/ragdoll ownership and avoid double-active bodies |
| Future mob/character | Any newly approved gameplay prefab | Must enter this register and pass the same acceptance gate before release |

Imported Mirror example characters and unused third-party demonstration prefabs are outside the gameplay conversion scope unless intentionally adopted into the game. Eggs and static camp/truck objects are not skeletal characters; their physics/collision belongs to separate interaction/vehicle work.

## Staged execution and ownership

1. **Intake gate:** source preservation, importer/tool verification, full visual hierarchy and deformation review. Deliver a bone-role map and repair/re-rig decision for raptor, iguanodon and soldier.
2. **Raptor proof:** stabilize scale/orientation and bind pose; fix weights; minimum idle/walk/run/stalk/turn/attack anticipation/contact/retreat clips; agree root-motion and velocity policy with Hunt & Dinosaur. Do not use generic naming to guess joint physics automatically.
3. **Ragdoll proof:** choose a simplified set of meaningful physics bones (not every finger/eye joint), fit colliders, set masses/limits/self-collision exclusions, and coordinate Animator/NavMesh/controller shutdown. Test collapse, contact impulse, grabbing, dragging, winching and securing. Preserve cargo ID/value independently of skeleton replacement.
4. **Player lifecycle:** one authoritative alive/downed/dead/body-recovered/revived transition path; transfer velocity into physics safely; release seats/grabs, disable duplicate controllers, restore movement only after clearance checks. Validate local camera/spectate and remote pose representation.
5. **Iguanodon conversion:** repeat the proven pipeline with species-specific anatomy and stalking/flee animations; do not blindly reuse raptor joints or humanoid retargeting.
6. **Remaining species:** convert every row above and log evidence. Pteranodon wings/carry release and T-Rex size/mass require dedicated cases.
7. **Regression gate:** profile simultaneous living mobs, settled carcasses, active ragdolls and truck cargo. Sleep or simplify distant/inactive physics when appropriate without silently removing promised recovery behavior.

Creature specialist owns skeletons, skinning, clips and ragdoll preparation. Hunt owns state/attack semantics; Player owns controller/lifecycle; Vehicle & Recovery owns haul forces and cargo constraints; Networking owns simulation authority and synchronized transitions; Physics Review verifies stability; QA owns repeatable coverage evidence. One writer owns each creature prefab during integration.

## Acceptance evidence required per gameplay character

- Visual deformation tests for neck, jaw, shoulders, hips, limbs and tail/wings as applicable; feet/ground contact and mesh bounds/culling checked.
- Animations and attack windows match movement speed and physical contact; no default rigid pose sold as finished locomotion.
- Living collisions and attack impacts cannot damage through cover or apply runaway impulses each tick.
- Death disables navigation/animation/controller conflicts, activates the intended physics body once, and transfers identity without duplicate rewards or bodies.
- Ragdoll joints remain stable during falls, winching, terrain snags, cargo securing and player revival/recovery.
- Host and clients agree on state, damage, ownership and collision outcomes; reconnect/seat/carry interruptions have explicit cleanup.
- Recovery and performance evidence recorded in a playable packaged build. Structural metadata inspection alone never passes this gate.

## Additional model arrivals

- Parasaurolophus.glb: saved source, 0 skin(s), joints [], 0 animations. Needs the same anatomical/deformation/animation/ragdoll audit as other creatures; metadata is not approval.
- trex.glb: saved source, 0 skin(s), joints [], 0 animations. Needs the same anatomical/deformation/animation/ragdoll audit as other creatures; metadata is not approval.
