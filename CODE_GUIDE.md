# Code guide and maintenance conventions

Updated 2026-12-12. This documents current behavior; planned systems are in [REVAMP_PLAN.md](REVAMP_PLAN.md).

## Style to preserve

Use the existing domain folders, Inspector Header/Tooltip sections, small named methods, configurable references, and explanatory comments as the baseline. Do not copy existing bugs or legacy single-player assumptions into new systems.

Every first-party script should explain its purpose, where it belongs, required components/Inspector setup, important collaborators, and non-obvious limitations. Document public APIs with XML summaries when callers need lifecycle, units, state, or side-effect information. Inline comments should explain intent, ordering, assumptions, and unusual math rather than narrate assignments. Add Tooltips for tunable values with units and meaningful limits. Keep comments updated when behavior changes. Never describe a proposed feature as already implemented.

Use PascalCase for types, methods and properties; _camelCase for private runtime fields; camelCase for serialized private Inspector fields, following this project. Do not rename existing serialized fields just for style. State machines should describe their states and transition reasons, with shared cleanup for interruption/death. Keep runtime instance state out of shared definition assets.

## Folder ownership

First implementation slice: `Assets/Scripts/Prototype` owns the isolated network player, target, cargo identity, delivery and session integration. `Vehicles` owns truck motion/power, `Recovery` owns winching/cargo placement, `Economy` owns pure ledger and replicated run state. `Assets/Editor/Prototype` builds and verifies the separate scene. These scripts use `ClawCanopy.Prototype`; legacy types/serialized references are preserved. See [PROTOTYPE_GUIDE.md](PROTOTYPE_GUIDE.md) for setup and limitations and [RIGGING_STATUS.md](RIGGING_STATUS.md) for rig coverage.

`Assets/Editor/World` owns separate-scene forest generation, original-terrain inspection, authored road/ground art, existing-asset scenery, truck visual/wreck fitting and model previews. Generated mesh/material derivatives live in `Assets/Art/ForestEnvironment`; source models remain in `ImportedModels`. `ForestSceneAudit` records geometry/light inventory, not runtime frame rate. `Tools/Build/WatchProgress.cmd` is a read-only visible Command Prompt monitor. The prototype visibility meter displays the same posture/grass/light multiplier used by sight range; it does not claim awareness of every creature or replace physical occlusion.

- Assets/Scripts/AI: dinosaur behavior, perception, coordination and spawning.
- Assets/Scripts/Player: health, visibility, light control and player-specific state.
- Assets/Scripts/Items: item definitions, inventory, pickups and legacy harvesting.
- Assets/Scripts/Environment: world triggers and environmental effects.
- Assets/Scripts/UI: views and interaction presentation; avoid business rules here.
- Assets/Scripts/FireArm.cs: existing weapon implementation; retain its path for this documentation pass. Group future weapon work into a Weapons domain when the feature warrants migration.
- Assets/StarterAssets: imported foundation with project-customized FirstPersonController and StarterAssetsInputs. Track custom behavior here carefully; do not blanket-edit imported utilities.
- Assets/Scripts/Steamworks.NET and other vendor folders: imported integration, not a cleanup target. Preserve licenses and upstream source.
- Assets/Art/ImportedModels: preserved supplied source GLBs, including the rejected camp which is excluded from gameplay. Files being present does not establish importer compatibility, scene setup, licensing, or gameplay readiness.
- Assets/ScriptTemplates/Editor: editor-only template setup utility; keep editor code out of runtime builds.

Add future Vehicles, Recovery, Hunts, Economy, Core, Persistence and Networking folders when their first real implementation lands. Avoid empty scaffolding and generic catch-all manager classes. Add per-domain README notes as setup becomes more complex.

## Script inventory

Keyboard controls live in [FieldKeys.cs](Assets/Scripts/Prototype/FieldKeys.cs). The Settings subpage saves a local layout. PrototypePlayer.Update reads held and pressed actions before sending the existing Mirror commands. HUD reads FieldKeys.Label for local prompts. Keep enum order, defaults and menu titles aligned. See [controls handoff](Docs/controlsHandoff.md).

Supplied art: `SuppliedPlayerVisualBuilder` owns the player child/controller/clip derivatives; `PrototypeCrewVisual` reads replicated movement for presentation. `SuppliedRaptorVisualBuilder` and `SkinWeightTransfer` bind the supplied mesh to the working rig. `SuppliedVisualValidation` captures sampled poses; `PrototypeModelBuildCheck` is an explicit development-command-line packaged asset check. Source GLBs stay untouched. Setup, verified scope and art/lifecycle limits: `Docs/SuppliedModelIntegration.md`.

Creature scale: `CreatureScaleProfile` stores target height, body length and wingspan in metres (one Unity unit per metre). `CreatureScaleLibrary` creates defaults only for missing profile assets and preserves existing values. `CreatureScalePreview` makes art-only comparisons; a preview does not imply that the species is integrated or supported in gameplay. See [Docs/CreatureScale.md](Docs/CreatureScale.md) and [Docs/BuildAutomation.md](Docs/BuildAutomation.md).

Wildlife animation: Wildlife.Meal reports stationary consumption. PrototypeHuntTarget replicates its activity changes. PrototypeDinosaurVisual restores the previous offset before Animator evaluation and applies WildlifeMealPose in LateUpdate while alive. CrewRagdoll handles player falls and reset independently. Creature rigging and animation owns bone alignment and contact checks.

Prototype creature visuals: `PrototypeDinosaurVisual` owns animation presentation; `PrototypeCorpseHull` enables the authored colliders. `PrototypeCreatureRagdoll` owns host articulation, remote bone presentation and cargo freeze/relocation. `ExistingDinosaurVisualBuilder` fits package rigs from sampled skin vertices and rejects nonuniform bone scales. First jointed implementation and evidence limits: `Docs/RagdollPrototype.md`. `ForestHuntPlacement` authors checked clearing starts; `ForestOverviewCapture` renders a temporary inspection view. Player rescue remains a separate lifecycle.

| Script | Responsibility |
|---|---|
| [ AI/DetectionUtils.cs ](Assets/Scripts/AI/DetectionUtils.cs) | Shared visibility-scaled distance test used by dinosaur perception. |
| [ AI/DinoNest.cs ](Assets/Scripts/AI/DinoNest.cs) | Nest ownership, proximity checks and egg spawning for nest defenders. |
| [ AI/DinoSpawner.cs ](Assets/Scripts/AI/DinoSpawner.cs) | Places solo dinosaurs, coordinated raptor packs and nest guardians. |
| [ AI/EnemyAI.cs ](Assets/Scripts/AI/EnemyAI.cs) | Generic wandering, chasing or fleeing dinosaur with health and melee attacks. |
| [ AI/IDamageable.cs ](Assets/Scripts/AI/IDamageable.cs) | Shared damage contract used by firearms, dinosaur health and enemy health bars. |
| [ AI/IguanodonAI.cs ](Assets/Scripts/AI/IguanodonAI.cs) | Initially peaceful dinosaur that flees after damage and stalks from behind. |
| [ AI/PachycephalosaurusAI.cs ](Assets/Scripts/AI/PachycephalosaurusAI.cs) | Charging dinosaur with a warning wind-up and post-charge recovery window. |
| [ AI/ParasaurolophusAI.cs ](Assets/Scripts/AI/ParasaurolophusAI.cs) | Nest guardian that grazes, warns, defends, flees and returns to its nest. |
| [ AI/PteranodonAI.cs ](Assets/Scripts/AI/PteranodonAI.cs) | Flying predator that circles, dives, carries or swipes the player. |
| [ AI/RaptorAI.cs ](Assets/Scripts/AI/RaptorAI.cs) | Individual raptor movement, feints, dodges, strikes and damage handling. |
| [ AI/RaptorPack.cs ](Assets/Scripts/AI/RaptorPack.cs) | Spawns and coordinates raptors, flanking roles, strikes and nearby pack alerts. |
| [ AI/TRexAI.cs ](Assets/Scripts/AI/TRexAI.cs) | Territorial T-Rex patrol, alert, roar, charge, attack and enrage states. |
| [ Environment/GlowbugSpawner.cs ](Assets/Scripts/Environment/GlowbugSpawner.cs) | Creates decorative glowbugs and animates them through one manager. |
| [ Environment/ScreenShake.cs ](Assets/Scripts/Environment/ScreenShake.cs) | Shared camera shake effect, decaying in LateUpdate. |
| [ Environment/StarGenerator.cs ](Assets/Scripts/Environment/StarGenerator.cs) | Builds a combined star mesh and keeps it centered on the camera. |
| [ Environment/TallGrassZone.cs ](Assets/Scripts/Environment/TallGrassZone.cs) | Trigger zone that adjusts PlayerVisibility grass occupancy. |
| [ Environment/WaterZone.cs ](Assets/Scripts/Environment/WaterZone.cs) | Trigger zone that prevents crouching while the player is in water. |
| [ FireArm.cs ](Assets/Scripts/FireArm.cs) | Handles raycast shooting, IDamageable hits, gun sound and URP bullet decals. |
| [ Items/Collectible.cs ](Assets/Scripts/Items/Collectible.cs) | Nearby E-key pickup that adds an ItemData to the local player inventory. |
| [ Items/Harvestable.cs ](Assets/Scripts/Items/Harvestable.cs) | Legacy nearby E-key interaction that grants money and destroys the object. |
| [ Items/ItemData.cs ](Assets/Scripts/Items/ItemData.cs) | ScriptableObject definition for inventory icons, stacking and item use. |
| [ Items/MushroomSpawner.cs ](Assets/Scripts/Items/MushroomSpawner.cs) | Scatters mushroom visuals, configures pickups and ensures trigger colliders. |
| [ Items/PlayerInventory.cs ](Assets/Scripts/Items/PlayerInventory.cs) | Owns hotbar item stacks, held models and consumable use. |
| [ Player/FallDamage.cs ](Assets/Scripts/Player/FallDamage.cs) | Converts peak downward airborne speed into damage when landing. |
| [ Player/FlashlightController.cs ](Assets/Scripts/Player/FlashlightController.cs) | Switches a flashlight between red and white modes with F. |
| [ Player/PlayerHealth.cs ](Assets/Scripts/Player/PlayerHealth.cs) | Tracks health, healing, damage and immediate local respawn. |
| [ Player/PlayerVisibility.cs ](Assets/Scripts/Player/PlayerVisibility.cs) | Combines posture, motion, grass and flashlight modifiers for AI detection. |
| [ Player/PlayerWallet.cs ](Assets/Scripts/Player/PlayerWallet.cs) | Tracks the current local player money total and additions. |
| [ UI/EnemyHealthBar.cs ](Assets/Scripts/UI/EnemyHealthBar.cs) | Positions a world-space health display above an IDamageable owner. |
| [ UI/HealthBar.cs ](Assets/Scripts/UI/HealthBar.cs) | Displays smoothed health from the local PlayerHealth component. |
| [ UI/Hotbar.cs ](Assets/Scripts/UI/Hotbar.cs) | Builds a five-slot-style hotbar and handles selection and selected-slot glow. |
| [ UI/MoneyDisplay.cs ](Assets/Scripts/UI/MoneyDisplay.cs) | Displays the local PlayerWallet money amount using a UI Text. |
| [ UI/PauseMenu.cs ](Assets/Scripts/UI/PauseMenu.cs) | Toggles pause menu, time scale and cursor state with Escape or gamepad Start. |
| [ UI/StaminaBar.cs ](Assets/Scripts/UI/StaminaBar.cs) | Displays smoothed stamina from the local FirstPersonController. |

## Existing behavior to keep visible

- DetectionUtils is distance-based, not occlusion-aware. PlayerVisibility approximates visibility with multipliers.
- Dinosaur deaths and nest eggs use instant-money Harvestable. Death timers conflict with recoverable quota cargo.
- Several components discover one player at startup; this is not multiplayer-ready targeting or HUD ownership.
- Pickups read proximity and E independently; a shared aimed interaction resolver is planned.
- Current player death immediately respawns. Ragdolls, quota penalties and truck recovery need explicit lifecycle integration.
- Hotbar builds UI in Start; inventory defers its first UI update. Preserve this ordering until replaced deliberately.
- Existing naming and folder differences are migration tasks, not reasons for broad mechanical edits.

## Change and verification checklist

1. Read the relevant scripts, Inspector references, scene/prefab use and domain notes first.
2. Define ownership and the acceptance criteria. Keep one writer per shared Unity asset.
3. Keep behavior changes separate from comment/organization changes. Move Unity assets with their .meta files, preferably in the Editor. Preserve GUIDs; review serialized references and migration attributes before renaming types/fields or introducing namespaces/assemblies.
4. Use new Input System. Cache stable dependencies; avoid repeated scene searches in hot paths. Profile physics, lighting and AI together. Centralize repeated deterministic validation instead of adding per-object polling without a reason.
5. Document changed setup, side effects, limitations and cross-system contracts in the same change. Add TODOs only with a concrete reason/task reference.
6. For logic changes, use meaningful targeted checks; verify scene/physics behavior in Play Mode and packaged builds as appropriate. Comments-only changes need byte-level confirmation that original code remains intact, not mirrored runtime tests.
7. Record what passed and what was not run. Keep CODE_GUIDE, roadmap and agent ownership aligned.

## Scope of the initial documentation pass

Added purpose/setup/limitation notes to all 34 project gameplay scripts directly under Assets/Scripts domains (excluding the imported Steamworks.NET integration). Existing source bytes after each added header were preserved. Existing inline/XML documentation remains intact. No files/types/serialized fields were moved or renamed. This is a documented baseline, not a claim that every method has been comprehensively audited or the planned architecture implemented.

Supplied roster: SuppliedIguanodonVisualBuilder and SuppliedLargeCreatureVisualBuilder own the remaining supplied skin derivatives; ExistingDinosaurVisualBuilder is canonical rig/skin regeneration for all four prototype species. SuppliedAssetRosterBuilder owns additional hunt starts, registration, rejected-camp removal and the safe scene wrapper for ForestPerimeterBuilder. PrototypeSessionManager registers the whitelist on host and clients; development actions select only those registered definitions. SuppliedRosterValidation checks all four source-specific targets and sampled poses. PrototypeModelBuildCheck supports the explicit -cs-assets-check flag; StageDevelopmentView is gated local-host flight inspection only.

ForestPerimeterBuilder owns persistent combined meshes and matte material derivatives under Assets/Art/ForestEnvironment/Perimeter. It adds no per-tree scripts, colliders or lights, and leaves the foreground assets and roads intact. Its ring is visual dressing rather than new playable terrain or a measured FPS guarantee. Project Coordinator maintains Docs/PROJECT_TRACKER.md as the current taskboard; roadmap/design and test reports retain their separate purposes.

## Supplied forest rendering

On-foot recovery lives in PrototypePlayer.Drag. The host applies the V input from PrototypePlayer and shares the existing PrototypeCarcass claim with PrototypeWinch. The forest host test stages a settled small carcass, checks for a conflicting claim and walks through the west log gap before releasing the body. The test uses simulated movement commands. Physical key input and remote players require separate playtests.

ForestHeroEnvironmentBuilder grades from the saved southern baseline before the supplied vegetation pass. SuppliedVegetationWorldBuilder owns the split tree, timber hide and river grove. ForestAccessBuilder fits physical obstructions around the western hunting pocket. ForestRouteValidation drives both bridges and the spur, then compares walking and truck access at the gap. The development environment capture suppresses the HUD only while staging the art review, including matched off/on flashlight shots. Forest review tools archive the resulting frames and flag conspicuous magenta pixels.

Run `python Tools/Build/checkpoint.py environment` with Unity open. SuppliedVegetationWorldBuilder fits the GLBs and preserves gameplay colliders. ForestInstances.Bake records world transforms for three levels per species. Rebuild after moving vegetation. The local camera drives distance grouping every two metres and GPU instancing every frame. Ordinary LOD renderers remain available on hardware without instancing. The packaged check verifies submission and captures images. Measure frame times separately.

ForestMeadowBuilder bakes gameplay grass volumes first. ForestFloorBuilder adds decorative verge grass, broad leaves and small supplied ferns using the same terrain and obstacle bounds. ForestMeadow submits camera-facing cells within each layer's distance budget. Keep the bend function and width in ForestFloorBuilder aligned with ForestGround.shader and recheck both bridges after edits. Decorative layers never grant stealth.

ForestRidgeRoad owns the alignment of the three northern road strips and the grading of NorthTerrain from its baseline. UV1 on those strips carries signed lateral metres and a negative marker. ForestGround, ForestFloorBuilder and ForestDrivingSurface consume that alignment for the tracks, planting and rolling resistance. The truck uses the nearest ground contact to distinguish the road from buried soil. ForestRouteValidation tests the loop, the climb and an off-road clearing.

ForestMeadowBuilder fits real grass volumes around routes, trunks and rocks. The second northern raptor starts in a nearby large bed when available. PrototypeHuntTarget samples sight and PrototypeGrass checks whether each proposed turn and step fits the same patch. RecoveryPlayValidation uses a host observer to test crouching and stalking.

### Adjustable flashlight and forest surfaces

PrototypePlayer owns F power, middle-click lens selection and scroll focus. Only a changed focus byte is sent to the host. Each viewer eases its cone locally. The development check stages three settings and requires intermediate frames before each capture.

ForestGroundArt starts with PT_Ground_Grass_Green_01. ForestFloorBuilder assigns LeafyGrass to terrain and road materials during the supplied vegetation bake. BladeGradient shades the separate blade geometry. ForestInstances keeps both redwood models in separate detail batches. Change cover footprints in ForestMeadowBuilder and validate crouching and stalking with the forest smoke test.

### Orbital transport

PrototypeDeliveryBay owns the runtime art anchor, truck interlock and one-shot ledger transaction. OrbitalPadArt evaluates the box animation against PrototypeRun.LaunchTime. OrbitalArt builds the four-seat pod and separate ship room. The orbital region of PrototypePlayer owns chair occupancy, input freshness, aim validation and the hold meter. PrototypeSessionManager resolves boarding, wipe and return through the existing quota ledger. Use the orbital checkpoint for both short and loaded route checks.

### River visibility

ForestRiverBanks joins the static terrain collision edges to the channel on scene setup. ForestGround blends damp soil by height and noise. RiverNightView runs on the local camera, caches the scene settings and restores them on disconnect. Eye height controls immersion. The replicated hunt clock drives cloud cover. FieldTorch draws the camera-mounted lamp and follows beam power, lens and focus. Its material has a faint emission so it stays visible without a world light.

### Field menu

PrototypePlayer routes Escape to FieldMenu unless the development panel owns focus. The menu uses a 1280 by 720 reference layout, the live PrototypeRun ledger and the local network roster. PlayerPrefs stores master volume and look sensitivity. Only the local player stops sending movement and interaction input. Disconnect is confirmed with a separate click, then dispatched from Update.


## Wildlife

The host runs Wildlife decisions via PrototypeHuntTarget. ForestHabitat locates food and water. PrototypeCarcass accounts for meals and salvage. CrewRagdoll drives local physics from replicated death state. Run python Tools/Build/checkpoint.py wildlife to exercise the separate Windows preview. The test sets specific needs to exercise feeding and drinking.

## Prototype HUD and menus

[HUD handoff](Docs/hudHandoff.md) maps the local PrototypePlayer.Hud view, PrototypeSessionManager lobby, FieldMenu styling and SessionMenus controls. The prototype uses a live network session while menus are open. F5 uses the existing host command checks and the player launch flag.

## Crew view and regression checks

PrototypePlayer.ViewPosition resolves the truck-local DriverViewPosition for the camera, remote flashlight and first-person observer. Player collision stays at the seat. PrototypePlayer.Spectator keeps a client-only roster, restores hidden meshes when switching and never transfers ownership. MoveCrew clears interpolation buffers during a snap while preserving the reliable position history on host and clients.

Use python Tools/Build/checkpoint.py crew-preview for an independent package while a wildlife night occupies the other build. Run python Tools/Build/capture_hud.py --crew or python Tools/Multiplayer/pod_pair.py switch --build Builds/CrewPreview. The four-player switch test generates local mouse input in a development player. Leave its window focused.
