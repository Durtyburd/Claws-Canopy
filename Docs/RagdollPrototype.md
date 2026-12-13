# Articulated creature prototype

The existing package Velociraptor and Iguanodon have a first jointed corpse implementation. Supplied replacement GLBs and the player do not yet use this setup. This is a staged physics proof, not completion of every creature's ragdoll gate.

## Ownership and setup

- `ExistingDinosaurVisualBuilder` fits the idle skin, builds 15 anatomical colliders, and adds 14 child rigidbodies with limited ConfigurableJoints. Root_M remains part of the original cargo Rigidbody, so identity, hook and payout stay on one network root.
- Original species masses remain 55 kg / 300 kg across the articulation. The anchor receives 40%; other bodies share 60%. Solver iterations, damping, projection and self-collision exclusions favor a bounded prototype. Joint limits are initial uniform limits, not finished anatomical tuning.
- `PrototypeHuntTarget` transfers bounded movement velocity, disables its controller, enables the hull and activates articulation. A small roll starts collapse from a balanced idle pose. `PrototypeDinosaurVisual` yields to physics instead of playing a competing death animation.
- `PrototypeCreatureRagdoll` simulates only on host/offline authority. Remote bones are kinematic and receive local poses at 10 Hz while moving, 1 Hz when frozen/settled. Remote presentation is still unverified.
- Small secured cargo freezes immediately. Release restores articulation. `Relocate` moves every body coherently for unloading/test staging; moving only a dynamic rig's root leaves limbs behind and creates joint error. Large secured cargo keeps articulation active for towing.

Run `dinosaur-visuals` through the existing editor command workflow after compilation to regenerate saved target prefabs. Do not edit source package rigs. Each new anatomical mapping needs its own visual, contact and joint tests; names/bone count alone are insufficient.

## Evidence and remaining checks

`forest-smoke` checks host animation initialization, death handoff, finite settling bounds, joint-anchor separation, secure freeze, hook/delivery and existing bridge/perception checks. Both-size settling and small recovery passed at 08:16:58 UTC on December 13. Read `forest-play-result.txt` for the latest result.

`loaded-smoke` passed at 08:19:13 UTC on December 13: secured small corpse, actual root/limb following, both crossings, route turns and single payment. Earlier failures exposed stationary yard targets blocking the road and an autopilot that failed to brake for the final turn. Forest starts use authored clearing markers with terrain/clearance checks; route control brakes before tight corners. This one host route does not establish remote, large-body or long-session stability.

Open: visual collapse/deformation from moving attacks; large-body winching/bridge towing; unload/re-hook stress; snags and repeated impacts; remote/late-join bone poses; multi-creature performance; supplied replacement rigs; and the separate player downed/dead/revival lifecycle. Current small cargo uses the prototype's constrained transport, not a full simulation of loose loads shifting on the bed.

## Forest and capture tools

`forest-hunts` authors three small and one large start in clearings and saves only the generated forest scene. Run again after changes to terrain or landmarks. Empty scene-location arrays retain the isolated yard's legacy staging.

`forest-overview` renders the saved map with temporary bright inspection lighting, no fog, and a temporary camera. It restores lighting and removes temporary objects; output is a layout inspection, not a screenshot of normal night lighting. The overview exposed that the custom ground shader required UniversalForwardOnly to render in the PC deferred path. Ground collision had existed even when those surfaces were visually omitted.
