# Supplied raptor and player integration

December 13 checkpoint. Original `raptor.glb` and `soldier character 3d model.glb` remain byte-identical to their Downloads originals (SHA-256 verified). Working derivatives live in the project; source GLBs are preserved.

## Player

`SuppliedPlayerVisualBuilder` installs the 3,504-vertex, 67-bone soldier under `SuppliedCrewVisual` in `Player.prefab`. The root CharacterController, network identity, camera and movement authority remain unchanged. Owned idle/walk/run clips and a locomotion controller live in `Assets/Art/PlayerVisuals`. Clips omit fitted-root transform curves and planar hips travel; root motion is disabled. `PrototypeCrewVisual` reads replicated root displacement and retains its Animator reference across prefab reloads.

Local first-person ownership still hides the body; other observers render it. This pass does not add hands, crouch/crawl/seated poses, player ragdolls or rescue lifecycle. The idle is a static sampled walk pose pending authored idle refinement.

## Raptor

The supplied 58-joint rig has no clips and mislabeled anatomy. Measured negative-X `bone_1`…`bone_9` form the tail; the positively positioned `tripo::Tail_*` chain is in a forelimb. Its original hierarchy is not used as a ready-made animation/physics rig.

`SuppliedRaptorVisualBuilder` creates a 4,988-vertex mesh derivative bound to the existing 98-bone animated package rig. `SkinWeightTransfer` transfers nearby reference weights through a reusable spatial tree. Skull/tongue/eye influences follow Head_M, fine claws follow wrists/ankles, and lateral influences stay on the corresponding body side. This avoids incompatible fine-joint pivots and opposite-leg blending. Rest geometry is checked against the source fit before saving.

The existing network/cargo root and articulated physics remain. Live hit capsule fits the supplied mesh. The reference builder now aligns head-to-pelvis toward +Z before fitting longitudinal length, and compensates snapshot scale before world conversion. `dinosaur-visuals` reapplies the supplied skin when its working derivative exists. First-pass foot contact, claw/neck weighting and facial articulation still need art refinement; the supplied skeleton itself has not been repaired.

## Evidence

- Pose/root/finite-weight checks passed at 15:22:16 UTC across idle/walk/run and raptor attack samples. Reviewed model renders are in `Docs/ArtPreviews`; they are not gameplay screenshots.
- Forest host recovery passed at 15:27:36 UTC: crew Animator initialization, dinosaur handoff/settling/joint checks, hook/secure/delivery and existing perception/bridge checks.
- Full loaded small-body loop passed at 15:30:34 UTC. The test now aims inside the unchanged delivery platform; the smaller corrected hull no longer triggers it while parked outside.
- Windows build succeeded at 15:39:45 UTC. Explicit `-csdev -cs-model-check` passed at 15:40:49 UTC: real host/night, supported model materials, initialized Animators, living capture and articulated raptor death. This does not verify keyboard toggles or remote co-op.

The standalone check writes `ModelChecks/result.txt` and two actual game captures beside the executable, then exits. Normal/dev shortcut play never runs it automatically. Inspected copies are in `updates/2026-12-13_10-40-46_standalone-supplied-models.png` and `...10-40-48_standalone-supplied-ragdoll.png`. The crew shown beside the raptor is an explicitly visual inspection fixture, not a remote player.

Packaging encountered a dirty original SampleScene. Its prior disk state was copied to `prototype-validation/SceneBackups/SampleScene_disk_20261213_153844.unity` and its open state to `Assets/Scenes/WorkInProgress/SampleScene_open_20261213_153844.unity` before persisting the current scene. Neither recovery copy is build content or part of the source milestone staging.

## Scale direction

The user confirmed one human reference at 1.8 m and a roughly human-height movie-style raptor. Current raptor fitting uses 3 m overall length, preserving proportions. The new species-scale pass will centralize the rest of the roster and update physics/hauling/spawn clearance alongside visual size. Do not infer that every legacy or future species is already calibrated from this two-model checkpoint.

## Reproduce

After compilation: `player-visuals`, `dinosaur-visuals` (or `raptor-visuals`), `supplied-visuals-check`, `forest-smoke`, `loaded-smoke`, then `forest-build`, through `.prototype-request`. A packaged probe needs both `-csdev` and `-cs-model-check`. Use the documented updated result files; dispatch or generation alone is not verification.
