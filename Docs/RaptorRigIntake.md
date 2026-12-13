# Raptor GLB rig intake

Source: `Assets/Art/ImportedModels/raptor.glb`. This is a JSON/hierarchy inspection only; no Unity import, rendered anatomy, skin deformation, bind-pose, or physics test is included. Keep the source GLB unchanged. Node names suggest roles, but names alone do not prove anatomical placement.

## Structural facts

- glTF 2.0, one scene, one skinned mesh (`meshes[0]`), one skin with 58 joints (nodes 4–61), and no animation clips.
- Skin joints all descend from `tripo::Root` under `Armature`; the mesh node is a sibling of the joint root under `Armature`.
- Node `node_0` has a matrix orientation conversion above `Armature`. `Armature` and the joint nodes also use matrix transforms; there are no explicit node `scale` properties. Verify importer axis/scale and bind pose in Unity before authoring physics.
- Named axial segments: `tripo::Spine_0` … `tripo::Spine_5`, `tripo::Head_0` … `tripo::Head_4`, `tripo::Tail_0` and `tripo::Tail_1`. Most other joints are generic `bone_N` names.

## Candidate role map

| Ragdoll role | Candidate node(s) | Confidence from JSON alone |
|---|---|---|
| Pelvis / body root | `tripo::Root` | Low. It is the common joint ancestor, but may be a rig root rather than a pelvis joint. |
| Spine | `tripo::Spine_0` → `_1` → `_2` → `_3` | Medium for an axial chain; anatomical placement and which segment is pelvis/chest need visual confirmation. |
| Chest | `tripo::Spine_2` or `_3` | Low; choose only after overlaying joints on the torso mesh. |
| Neck | `tripo::Head_0` → `_2` (subset hypothesis) | Low. The full named chain is `Head_0` → `_1` → `_2` → `_3` → `_4`; split between neck and skull is unknown. |
| Head | `tripo::Head_3` / `_4` (subset hypothesis) | Low; jaw/head articulation is not established by names. |
| Tail | `tripo::Tail_0` → `_1` | Medium for tail association by name, but only two explicitly named segments; downstream generic bones may continue it. |
| Hind thighs / shins / feet | Unknown among generic branches | Very low. No left/right or leg names. Do not auto-assign by node number. |
| Forelimbs / arms | Unknown among generic branches | Very low. No shoulder/elbow/hand names or reliable forelimb mapping. |

## Exact joint parent chains

Top: `Armature` → `tripo::Root`.

- Unnamed axial-looking branch: `tripo::Root` → `bone_1` → `bone_2` → `bone_3` → `bone_4` → `bone_5` → `bone_6` → `bone_7` → `bone_8` → `bone_9`. Role unknown; do not assume this is a leg or neck.
- Named trunk branch: `tripo::Root` → `tripo::Spine_0` → `_1` → `_2` → `_3`.
  - Head branch: `_3` → `tripo::Head_0` → `_1` → `_2` → `_3`; `_3` has children `tripo::Head_4` and `bone_19`.
  - Second named branch: `_3` → `tripo::Spine_4` → `_5` → `bone_22` → `bone_23`. `bone_23` branches through `bone_24` → `_25` → `_26` and `bone_27` → `_28` → `_29`.
  - Tail-named branch: `_3` → `tripo::Tail_0` → `_1` → `bone_32` → `bone_33`; `bone_33` branches into `bone_34` → `_35` → `_36`, `bone_37` → `_38` → `_39`, and `bone_40` → `_41` → `_42`.
  - Additional branches at `_1`: `bone_43` and `bone_44` (leaves).
- Remaining direct branches from `tripo::Root`: `bone_45` (leaf); `bone_46` → `bone_47` → `_48` → `_49` → `_50` → `_51`, with `_51` branching to `_52` and `_53`; `bone_54` → `bone_55` → `_56` → `_57`. These are possible limb candidates based on branching only; side and anatomy are unverified.

## Physics mapping hypothesis (not tested)

For a first ragdoll proof, target roughly 11–14 bodies: one body-root/pelvis, one chest, one head, two tail segments, two hindlimb segments plus a foot per side, and optionally one forelimb body per side. Keep small distal bones and extra head/tail branches animated or excluded until the mesh overlay shows they need physics. Identify actual limb chains and foot endpoints in Unity first; this JSON does not justify assigning a particular `bone_N` to a side or joint role.

Use configurable joint anchors placed at observed pivots, limited angular motion, and no self-collision for adjacent segments as initial hypotheses. Fit collider shapes and mass ratios to the imported model after scale/orientation are confirmed. Then test bind pose, collapse, floor contact, impulses, hauling and self-collision. None of these constraints or behaviors has been tested yet.
