# Art preview index

These files are inspection renders and reference images, grouped by what they show. They document model fit, rig/pose presentation, or imported art; they are not screenshots of the running game. For actual in-game captures, see [updates/](../../updates/README.md).

## Original imported source previews

`camp.png`, `soldier_character_3d_model.png`, `truck_front.png`, `truck_rear.png`, `raptor.png`, `iguanodon_model.png`, `Parasaurolophus.png`, and `trex.png` are the original imported-asset preview set. These are useful as source/identity references, not proof of rig compatibility or gameplay integration.

## Crew and supplied raptor: generated pose previews

- Crew fit and animation: `crew_initial_fit.png`, `crew_SoldierIdle_InPlace.png`, `crew_SoldierWalk_InPlace.png`, `crew_SoldierRun_InPlace.png`.
- Supplied raptor fit and animation: `supplied_raptor_initial_fit.png`, plus `supplied_raptor_Velociraptor_New_{Idle,Walk,Run,Attack}.png` and matching `_side.png` views. Each pose has a front/three-quarter presentation and a side presentation for silhouette and fit inspection.
- `supplied_raptor_bind_side.png` shows the supplied raptor bind pose from the side.

The generated set is the more recent pose/fit inspection pass; it is still evidence for visual review, not gameplay capture or automatic acceptance.

## Diagnostic and reference views

`raptor_source_front.png`, `raptor_rebound_idle0.png`, and `raptor_rebound_idle_side.png` are source/rebound comparison diagnostics. `reference_raptor_side.png` is a side reference view. `raptor-unity-bones.txt` is a text bone inventory, not an image preview. Keep these distinct from the supplied-raptor animation renders when comparing source anatomy, rebound behavior, or Unity skeleton setup.

## Creature scale comparisons

`creature_scale_*.png` compares available art against the 1.8 m crew reference. [CreatureScaleReport.md](CreatureScaleReport.md) records measured dimensions and sources. These use disposable static snapshots of sampled skins so legacy rigs retain their pose during capture; source models are preserved. Compy art remains pending. A comparison does not establish gameplay integration, rig acceptance or hauling balance.

Current visual review: raptor, iguanodon, Parasaurolophus and T. rex comparisons show their subjects. Stegosaurus, Pachycephalosaurus and Pteranodon captures still have a framing defect and are not accepted; measured report dimensions alone do not resolve it.

## Review and retention notes

File timestamps can help identify a generated batch, but the newest timestamp does not establish visual acceptance. Review the image itself for deformation, grounding, orientation, proportions, and pose readability, then record any acceptance in the relevant task or rigging notes. Preserve imported source previews and diagnostic evidence. If repository size becomes a concern, consider excluding regenerable duplicate pose renders from commits only after retaining an accessible generated copy and documenting how to recreate them; do not discard original source references.

## Supplied gameplay roster poses

The supplied_roster_*_{idle,walk,run,attack}_{front,side}.png set and SuppliedRosterReport.md concern the actual four gameplay prefabs, separate from source-only scale comparisons. Samples pass finite weights/geometry and stable-root checks, but numerical PASS is not final visual acceptance. Iguanodon running foot/claw distortion and T. rex posture/foot contact remain open. Parasaurolophus/T. rex derivatives now preserve the supported imported glTF shader and textures.
