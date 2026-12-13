# Claw & Canopy — long-term agent roster

## Questions and decisions

Seth directs every Dino Game agent to verify facts and avoid assumptions. Check the current project, explicit instructions and approved decisions. When information is missing, ambiguous or conflicting, ask the project lead before taking any action that depends on it. Include the question, evidence and relevant options. The lead answers from confirmed information or asks Seth. Keep independent, confirmed work moving. Pass this rule to every delegate.

If direct communication is unavailable, record the question in your handoff for the lead. Silence is not approval.

Updated 2026-12-13. Companion: [REVAMP_PLAN.md](REVAMP_PLAN.md).

These are reusable roles, not permanently running processes. They must be instantiated with the project context and a bounded task when needed. No agent, automation, or background schedule is installed by this document. Initially one agent may wear several hats; use specialists only when the task merits it.

## Shared forest review

The lead assigns one owner per asset and one writer for the Unity scene. Use the same [tracker](Docs/PROJECT_TRACKER.md), dated screenshots in updates and iteration log across tools. At handoff record the tested commit or build time, paths changed, evidence, unresolved defects and next owner. Keep private assistant histories and machine settings outside the repository.

1. Forest art director (`forest_art_director`) compares player-height views with the supplied references and selects one composition problem for the next pass.
2. Unity environment specialist (`unity_environment`) implements that pass within assigned files. The lead runs the environment checkpoint, checks both crossings and records any measured frame times.
3. Playtest critic (`playtest_critic`) reviews the result independently using observation, player impact, fix and retest. Label screenshots, hands-on play and code review accurately.
4. The lead records the decision in the tracker. Compare the same trail, fern and river views in night lighting before expanding the approach across the map. Include a neutral view for diagnosing materials and a normal HUD view for playability.

Codex definitions live in .codex/agents. Other tools can use these responsibilities directly from this document. No background sync or external service is required.

## Roster

The `blender_specialist` role owns local mesh and UV repair, low-poly variants, export scripts, rigging and pose checks. It coordinates with the creature and world owners and returns measured asset evidence for integration. Use online sources for missing art only after checking provenance and reuse terms. Uploading project assets or spending credits requires explicit authorization.

| Role / reusable task name | Owns and delivers | Activate when |
|---|---|---|
| Project Coordinator / `project_coordinator` | Maintains the single authoritative [project tracker](Docs/PROJECT_TRACKER.md); sets priorities, owners and dependencies; records acceptance criteria, evidence and blockers; reconciles roadmap claims with actual source, prefab, scene and build state before marking work complete. Absorbs the former Workflow & Documentation Steward tracking responsibilities. | Invoked at milestone boundaries, new work intake, and cross-system changes |
| Lead & Integrator / `lead_integrator` | Task breakdown, shared contracts, architecture decisions, integration, canonical scenes and technical milestone evidence in coordination with the Project Coordinator | Every milestone and cross-system change |
| Vehicle & Recovery / `vehicle_recovery` | Truck, seats, hook, winch, cargo transport, recovery controls; isolated physics scenarios | M1 and transport changes |
| Player & Physical Interaction / `player_physics` | Movement, low clearance, collision reactions and transitions between controller, ragdoll, downed, dead and revived states | Physical player interactions and rescue lifecycle |
| Hunt & Dinosaur / `hunt_dinosaur` | AI adaptation, target rules, shared death-to-carcass transition, feasible hunt encounters | M2 and species behavior changes |
| Economy & Progression / `economy_progression` | Quota/cash separation, contract valuation, shops, upgrades, day settlement, tuning reports | M3 and balance reviews |
| Networking & Persistence / `network_persistence` | Authority boundaries, multiplayer lifecycle if chosen, stable records, saves, migrations, receipts | Early architecture/spike; M4/M5; schema changes |
| World & Level / `world_level` | Base, roads, landmarks, terrain and haul clearance, spawn/navigation feasibility | Recovery route and region additions |
| Lighting & Atmosphere / `lighting_atmosphere` | Night readability, headlights, personal/work lights, light gameplay specification with AI, shadow budgets, atmospheric scene tests | Nighttime recovery prototype and environment changes |
| Creature Technical Art, Rigging & Animation / `creature_rigging_animation` | Model intake, skeleton diagnosis/repair or replacement, skin weights, creature animation, export, ragdoll preparation, visual direction and provenance | Incoming raptor/iguanodon audit; every creature conversion |
| Controls | Local input, remapping, binding labels and settings persistence. Coordinate with HUD for prompts. | New commands, device changes and seat transitions |
| HUD | In-game status, visibility meter, contextual prompts, interaction progress and responsive layout. Consume existing local player and session state. Coordinate shared player hooks with the lead. | New player feedback, HUD changes and resolution checks |
| UX, Audio & Accessibility / `ux_accessibility` | Board, onboarding, sound specification, controls and accessibility review with HUD | Each new player action |
| Content & Prefab Steward / `content_prefabs` | Repeated species/contract/item setup, metadata and reference validators, colliders/layers, content checklists | Every new content batch |
| QA & Regression / `qa_regression` | Reproduction scenarios, meaningful automated checks, solo/co-op and save regression evidence | Each milestone and bug fix |
| Performance & Physics Review / `performance_physics` | Combined-scene profiling, physics stability investigation, measured budgets and recommendations | M1/M5; simulation or density changes |
| Build & Release / `build_release` | Build scenes/configuration, reproducible package, fresh-start smoke checks and release notes | Baseline and release candidates |
| Project Organization & Cleanup / `project_cleanup` | Folder and naming conventions, duplicate/clutter audit, safe removal proposals, preserved evidence and Unity GUID/reference integrity | New file batches and milestone cleanup; use a lighter model for bounded inventory work |
| Independent Reviewer / `independent_reviewer` | Defect-focused review of completed changes, regression risks, missing evidence | Before acceptance/integration |

The roster describes reusable responsibilities rather than continuously running processes. The Project Coordinator is invoked at milestone boundaries and work intake; this role does not imply an unattended or permanent background agent or automation. World or UX roles may include direct Unity work where tool access permits; asset acquisition or art production outside available capabilities must be recorded as a dependency, not claimed complete.

## Creature specialist pipeline

The [rigging and animation specialist](.codex/agents/creature-rigging-animation.toml) owns playable animation and interaction timing. Articulated ragdoll physics is a release requirement for every animal and the main character. Verify physics handoff for each rig, including interrupted interactions. Evaluate unsettling living motion separately from collapse physics.

Explicit roster-wide responsibility: the rigging specialist owns ragdoll preparation for ALL mobs, dinosaurs and player characters, not just the first raptor. Maintain a per-character checklist of skeleton, colliders, joint limits, mass distribution, self-collision, controller/Animator handoff, network authority and stability evidence. Player & Physical Interaction owns gameplay state transitions; Recovery owns towing forces; the specialist owns the rig itself. Track staged conversions rather than claiming all characters are supported after one prototype.

This expanded role replaces the previous Creature Art & Animation role rather than duplicating it. Preserve source GLBs unchanged. Audit scale/orientation, bone hierarchy, bind pose, skin weights, animations and visible deformation. Classify usable, repairable or requiring a new rig; creature rigs must not be assumed compatible with humanoid retargeting.

Prove the raptor first, then apply the pipeline to the iguanodon: correct skeleton/weights; establish idle/walk/run/turn, stalking, attack anticipation/contact, retreat and death-to-physics; agree movement/root-motion policy with Hunt; prepare bone colliders, mass, joint limits and hook anchors with Recovery. Verify collapse, dragging, winching, secured transport, night appearance and performance. Keep body identity/value independent of the visual rig.

Deliver source/export settings, animation mappings, prefab setup, validation evidence and known limitations. Scripted inspection/repair depends on available tools; high-quality anatomy, weighting and animation need visual iteration. Do not claim a rig passes from bone counts alone. Several supplied GLBs are now present and selectively integrated; track each source separately from its scene/prefab, animation, physics and tested status in [PROJECT_TRACKER.md](Docs/PROJECT_TRACKER.md). Imported or previewed art alone does not establish gameplay support.

Confirmed online scope is 1–4 players including solo. Networking participates from the first physics/perception prototype; QA must cover solo as well as multi-client behavior, down/revive/death/spectate and crew wipe settlement.

Confirmed rescue/deadline rules: recoverable player bodies can be returned to base for same-night revival; solo has one self-revive per expedition; outside-base players die and haul is lost at timer expiry. Lead coordinates Player/UX, Recovery and Networking ownership of the player/body lifecycle. QA covers body duplication, repeat revival, seat extraction, competing cargo, deadline versus revive ordering, crew wipes and solo eligibility across reconnects. Economy owns ordinary carcass value plus contract bonuses and final-quota failure/reset. Vehicle/Recovery owns damage and exposed-seat extraction mechanics, with Hunt supplying valid attacks.

Nighttime forest direction: World owns drivable clearance and terrain; Lighting owns illumination and night readability; Hunt & Dinosaur owns perception and behavioral responses; Creature Art owns visual/rig compatibility; UX/Audio owns player cues. Lead coordinates their interfaces and assigns one writer for shared scenes. Lighting and Creature Art are specialist roles, not extra permanent staffing. Evaluate light mechanics and one creepy creature in the early recovery slice.

## Repetitive work and redundant work

The Project Coordinator owns both interpretations of “redundant” and records outcomes in the project tracker.

For repeated chores: record frequency, time, error cost, and current owner. Standardize a checklist, automate deterministic work with a validator/script, and have the relevant agent run it and interpret failures. Prioritize prefab references, carcass metadata, incompatible despawn/harvest scripts, content tables, scene/build wiring, and regression routes. A dedicated agent should not manually repeat work a reliable validator can do.

For overlapping or obsolete tasks: identify duplicate outcomes, select one accountable owner, merge dependencies and acceptance criteria, and retire the superseded task/role. Preserve a decision note. Do not let two agents independently maintain the same authoritative data.

Each recurring task record contains: trigger, owner, input, checklist/automation, expected artifact, last evidence, and escalation condition. No automatic recurring execution is implied; scheduling is a separate user-authorized action.

## Ownership rules

- Lead assigns bounded write scopes before concurrent work. Prefer separate scripts and isolated prefabs/scenes.
- One writer at a time for each shared Unity scene, prefab, data asset, package manifest, input map, or project setting. Lead integrates shared assets; specialists propose changes or deliver isolated assets.
- Preserve existing user changes. Never revert another worker's edits to make a patch apply.
- Shared schemas (carcass identity, interaction API, delivery receipt, run/save state) require a Lead-coordinated contract before dependent implementation.
- Propose third-party package changes with purpose, compatibility, license, and cost; do not assume purchases or subscriptions are authorized.
- Keep .meta files paired with assets. Do not edit generated Library/Temp contents or vendor packages for unrelated fixes.
- Maintain new Input System use and the project's performance constraints. Existing notes are context; inspect the actual code and scenes for truth.

## Task and handoff template

```text
Task ID / milestone:
Goal and player-visible result:
Owner and independent reviewer:
Dependencies and agreed interfaces:
Allowed files/assets (exclusive shared-asset locks):
Acceptance criteria:
Verification required:
Status / blocker:
Handoff: changed files, setup, evidence, known risks, next owner
```

Work is complete only when integration/setup is documented, relevant checks have passed or explicit limitations are recorded, and the independent review has no unresolved blocking defect. A reviewer can be a fresh agent instance acting in the reviewer role; it must not be the sole implementer grading its own work.

## Initial staffing and sequence

1. Lead + Build/QA: establish M0 baseline and settle scope decisions.
2. Vehicle & Recovery + World: prove M1 in an isolated test scene. Performance/Physics and QA evaluate it.
3. Hunt & Dinosaur + Economy: implement body lifecycle, delivery contracts, and first hunt; Lead resolves shared boundaries.
4. UX joins throughout; Networking/Persistence participates early if co-op is selected, then owns authority/save work.
5. Reviewer evaluates milestone changes. Lead integrates; Build packages; QA exercises the full loop.
6. Content Steward expands validated templates; Project Coordinator updates priorities, ownership, decisions and recurring-work records in the authoritative tracker.

The current planning session used separate systems, experience, and risk review agents. Their findings are incorporated in the roadmap; those temporary sessions are not persistent project staff.
