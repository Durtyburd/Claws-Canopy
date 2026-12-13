# Existing Dinosaur Visuals: Velociraptor and Iguanodon

## Articulated prototype checkpoint — December 13

Both existing package rigs now have 14 child rigidbodies connected with limited ConfigurableJoints to the original cargo/pelvis anchor. Authored mass remains 55 kg small / 300 kg large. Death disables animation and activates host-owned articulation. Small secured loads freeze; unloading relocates every body coherently before restoring contacts. Remote peers use kinematic local-bone poses; active poses send at 10 Hz, frozen/settled poses at 1 Hz. Remote behavior has not yet been tested.

Forest smoke passed at 08:16:58 UTC: both-size handoff, bounded settling and joint separation, plus small secure freeze/delivery and the existing perception/bridge checks. Fallen orientation and physical COM determine bed placement. This is a first articulated implementation, not roster-wide ragdoll acceptance. Large towing, moving-animation death, snags, remote poses and player ragdolls remain open. Loaded-route reruns remain separate from unloaded bridge acceptance.

The older checkpoint below describes the preceding single-body build and is retained as history.

## Integrated prototype checkpoint — December 13

`ExistingDinosaurVisualBuilder` now fits these existing package models onto the small/large prototype target prefabs. It samples the idle pose and bakes its actual skin vertices for scale/ground placement, rather than trusting animation-wide renderer bounds. Source assets remain unchanged; material derivatives live in `Assets/Art/CreatureVisuals/Materials`.

`PrototypeDinosaurVisual` infers locomotion from replicated root movement, receives attack playback through the validated target RPC, and reads replicated death state. The death clip freezes at its final pose. `PrototypeCorpseHull` enables a simplified bone-aligned compound collider under the existing single cargo Rigidbody; the old proxy colliders are disabled. This is **not an articulated ragdoll**. Builder validation rejects nonuniform bone scales rather than silently distorting hull dimensions.

Forest host smoke passed at 07:48:10 UTC: initialized animators, living-target kill/death state, hook, secure, delivery and duplicate rejection, plus existing sight and bridge checks. Test staging now uses actual center of mass. The inspected `updates/2026-12-13_02-48-09_forest-recovery.png` shows the truck/recovery view, but does not establish all-body collider fit. Remote-client animation, full skeletal ragdolls, settling/dragging stability and supplied replacement-model integration remain open. The findings below are the original intake, preserved as context.

Read-only asset intake for using the supplied low-poly dinosaur models as visuals on the isolated prototype target/carcass. The imported package sources remain unchanged. This note records serialized prefab/controller facts and a safe integration shape; no Unity scene or prefab was edited or opened in Unity for visual validation.

## Findings

Both requested prefabs are skeletal visual assets, not ready-made gameplay actors. `Velociraptor_New.prefab` contains 102 GameObjects/Transforms, one Animator and one SkinnedMeshRenderer. `Iguanodon.prefab` contains 97 GameObjects/Transforms, one Animator and one SkinnedMeshRenderer. Both have an assigned Avatar and controller, have root motion disabled, and contain no Collider, Rigidbody, CharacterController, NetworkIdentity, or gameplay script components. Their named bones include `Root_M`, `DeformationSystem`, `Head_M`, hips, knees, ankles and a segmented tail; the velociraptor also has neck, jaw, tongue, toe and finger chains. The Iguanodon has corresponding neck, jaw, tail, toe and hand/finger chains. The skin mesh is present on each prefab, so the visible model is complete when instantiated with its materials.

The controller assets expose bool parameters. State names and useful switches:

| Species | Animator bools | States suitable for prototype | Source clips |
|---|---|---|---|
| Velociraptor_New | `isIdling`, `isWalking`, `isRunning`, `isAttacking`, `isDead` | `Velociraptor_Idle`, `Velociraptor_Walk`, `Velociraptor_Run`, `Velociraptor_Attack`, `Velociraptor_Death`; also `Velociraptor_Eat` | `Assets/polyperfect/Low Poly Animated Dinosaurs/- Meshes/Dinos/Velociraptor_New/SKM_Velociraptor_New_Animations.fbx` |
| Iguanodon | `isWalking`, `isRunning`, `isEating`, `isAttacking`, `isRoaring`, `isDead` | `Iguanodon_Idle`, `Iguanodon_Walk`, `Iguanodon_Run`, `Iguanodon_Attack`, `Iguanodon_Death`; also `Iguanodon_Roar` | `Assets/polyperfect/Low Poly Animated Dinosaurs/- Meshes/Dinos/Iguanodon/SKM_Iguanodon_Animations.fbx`; death is in `.../Iguanodon/SKM_Iguanodon_Death.fbx` |

The controller state names match clip names extracted from the FBX importer metadata. Velociraptor clip names include `Velociraptor_New_Idle/Walk/Run/Attack/Death/Eat` (and `Velociraptor_New_Attack_Arms`). Iguanodon clips include `Iguanodon_Idle/Walk/Run/Attack/Roar`; the separately imported death clip is `Iguanodon_Death`. The Iguanodon importer also has an `Iguanodon_Idle_To_Walk` clip. The death states have no outgoing transitions in the controller, matching a one-shot terminal visual. Use the death state once and leave it there.

## Prototype integration recommendation

Keep the current network/gameplay root as the authoritative object: it owns `NetworkIdentity`, `NetworkTransformReliable`, `Rigidbody`, `CharacterController`, `PrototypeCarcass`, and `PrototypeHuntTarget`. The `PrototypeHuntTarget` makes health, death, movement, attacks and target selection server-owned (`CanMutate` is server-only while connected). `PrototypeCarcass` owns cargo identity/claim/secure/delivery state and also gates claims/delivery until the same root target is dead. Continue to use that root for all colliders and interactions; `PrototypePlayer` resolves shots through `GetComponentInParent<PrototypeHuntTarget>()` and cargo through `GetComponentInParent<PrototypeCarcass>()`.

Put one supplied dinosaur prefab under a dedicated visual child on the root, with a local offset/scale set for the species. Its imported rig has no colliders, so it can be a purely visual child. Remove/disable the current prototype cube visual when adding it. Do not attach `RaptorAI`, pack scripts, imported AI, or a second network identity to the visual. Keep root motion off: the current target moves the root with `CharacterController.Move`, and the root network transform replicates that pose.

Use the root Animator (or a tiny adapter on the visual child) for presentation only. Drive the imported bools from server-owned target presentation state: idle by default; walk while the target advances; attack during the existing attack interval; set `isDead` at the server death transition and never clear it. The current hunt script has no public movement/attack/death presentation events and does not currently drive Animator parameters, so a narrow visual-state hook or a `SyncVar` presentation enum plus client-side adapter is needed. Ensure clients receive the visual state: changing Animator bools only on the server does not itself replicate them. A server-authoritative `NetworkAnimator`, or a compact server-synced state enum observed by each client, is appropriate. Keep damage, movement and cargo eligibility independent of Animator state.

For the current simple corpse proof, `TakeDamage` disables the CharacterController, makes the single cargo Rigidbody dynamic, and adds torque. The supplied rig does not include bone colliders or joints, so its death clip may play as a visual overlay/standalone collapse before the root body tips, but it cannot produce a ragdoll. To preserve actual recovery physics, leave the single root Rigidbody/collider responsible for cargo contacts and continue the current single-body collapse. If playing the death animation, freeze/secure the visual pose after the clip; do not add per-bone physics as part of this visual integration.

### Suggested mappings

- **Velociraptor:** default `isIdling=true`; set `isWalking=true` while pursuing; set `isAttacking=true` for the existing strike window; on death set `isDead=true` and make it terminal. `isRunning` is available if target speed later distinguishes a run; do not set walking and running simultaneously. The `Eat` state is optional and unrelated to the present prototype lifecycle.
- **Iguanodon:** default idle is the controller's entry state; set `isWalking` or `isRunning` as appropriate; `isAttacking` during an attack; `isRoaring` only for a deliberate roar; `isDead` on death. It has no `isIdling` bool, so return to idle by clearing the action/movement bools. `isEating` is optional.

For either controller, treat these bools as mutually exclusive state requests where transitions expect exclusive conditions. Clear the previous locomotion/action bool before asserting the next. The `PrototypeHuntTarget` currently does not have locomotion and attack event callbacks, so exact animation windows need to be hooked to its existing movement and `_attackTimer` branches rather than inferred from the imported AI systems.

## Limits and next gate

This was serialized asset/source inspection only. Prefab YAML confirms the Animator, Avatar, controller, renderer and absence of gameplay/physics components; it does not prove scale, pose, clip quality, material appearance, network animation behavior or collisions in play. The package's rig bones are suitable for skeletal animation, but there are no bone colliders, rigidbodies or joints and no corpse ragdoll setup. Keep the separate 58-joint new raptor rig effort distinct: this note only identifies reusable existing animated visuals and is not evidence that that rig is animated or ready for physics.
