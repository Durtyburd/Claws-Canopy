# Confirmed design decisions

## Forest direction · 2026-12-13

- Use one Unity unit per metre throughout the world. Compare new models, collision, doorways, seats and interaction points to the 1.8 m standing player. Giant redwoods should vary from 250 to 300 feet (76.2 to 91.44 m), with thick trunks.
- Fill grassy ground with foliage. Keep rocks readable by tapering the grass around them. Dense patches should cover crouching players and animals that physically fit. Only Iguanodon can use a small patch despite its size. Keep exposed body parts visible.
- Use grass on turf and dirt in wheel tracks. Grade puddles into the road with matching collision.
- The first landmark leaving camp is a giant split redwood beside an overgrown logging trail.
- Give players a reliable main haul route, tighter branches that reward careful driving, and areas accessible only on foot. A crew must be able to drag a carcass slowly from a walk-in hunting area to a parked truck.
- Use F for flashlight power. Middle-click changes lens. Scrolling up focuses the beam for distance and down widens it for nearby areas. Off saves charge.
- Keep roads navigable and discourage off-road shortcuts through dense understory and higher rolling resistance.
- With the flashlight off, players can follow the road and distinguish silhouettes. Finding movement in cover should take light.
- Source only free external game assets that permit commercial use without credit. Keep source and license evidence internally.

## Latest map and scale direction — December 13

- Use the user-supplied redwood concept in `Docs/ArtReferences/RedwoodForestConcept.jpg`: giant flared trunks, dense fern/groundcover, river valleys/waterfalls, clearings and ridges, adapted to stylized nighttime gameplay.
- Use a fixed 1.8 m human reference and put all dinosaurs into coherent species-relative scale. Keep uniform proportions; scale collision, physics, hauling and placement checks along with art.
- Raptor choice explicitly confirmed: human-height movie-style raptor, retaining its current hunting role. It is not intended as a small scientific Velociraptor.

December 13, 2026. These are user decisions, not claims of implemented gameplay. Newer explicit decisions supersede older roadmap alternatives. Working title: Claw & Canopy.

## Forest, water and travel

- One large road loop with shortcuts, dead ends and multiple hunt clearings; use the environment assets already owned/imported.
- Shuffle some roadblocks and encounters between nights. Small obstacles can be cleared; major blockages require a detour.
- Players can swim slowly. Deep water disables truck driving. A front winch can anchor to nearby objects for truck self-recovery, sacrificing the attached dinosaur. Shape banks with recovery room and anchor opportunities; this system is pending.
- Portable emergency batteries can be carried or bought. A damaged/disabled truck is field-repairable with a repair item.
- Camp barriers provide limited physical protection. Dinosaurs can enter camp at night; the crew becomes safe only after extraction. Provide a dedicated extraction building, inspired by R.E.P.O. At the deadline, camp crew extracts automatically; outside players die. The building's exact extraction boundary still needs an explicit implementation rule.
- The daytime shop is a different location, safe from dinosaurs.

## Crew and recovery

- Downed rescue window: 30 seconds. Field rescue is reusable, takes time and exposes the rescuer.
- Dead players spectate surviving teammates. Crew can launch a fallen teammate on the cargo pad during the same night.
- Equipment stays recoverable after death; if unrecovered/unrecoverable it returns to camp the next day. This does not imply retaining equipment across a failed quota/run reset.
- Late joiners spectate until the next night.
- Any player may start early extraction once living crew returns, using a short cancellable countdown.
- Host loss ends the session; resume from the last saved camp checkpoint on the next host session. No host migration required.

## Money, hunting and information

- Shared crew wallet; any crew member can purchase equipment. Quota credit remains separate from spending.
- Heavy damage reduces carcass value; careful kills and recovery preserve it.
- Limited ammunition bought at camp, with occasional scavenged supplies.
- HUD: health, stamina, batteries, timer, quota and short interaction prompts.
- Compy carriers can be hit or shot to break a player carry when fewer than three remain attached. Existing thresholds remain three for players/small corpses and five for giant corpses.

## Delivery workflow

- Continue through roadmap tasks without waiting after each milestone.
- Refresh the executable periodically at tested milestones. Provide normal and developer shortcuts; developer shortcut passes `-csdev`, ordinary launches have no cheat controls.
- Push reviewed/tested source milestones periodically to the existing GitHub repository and branch. Preserve unrelated local edits; do not silently include pre-existing deletions/vendor modifications.
- Keep organized documentation, brief iteration lessons, and occasional inspected game captures in `updates/`.

## Final planning answers (December 13)

- Only the dedicated dinosaur delivery platform credits cargo. Anything not submitted before extraction is lost.
- Extract to the separate shop between nights; deploy back into the forest afterward.
- Initial quota cycle: three nights. Meeting quota early leaves the remaining nights available for extra earnings.
- Save after extraction and shop purchases; reload into the daytime camp/shop checkpoint. The host selects one of three slots, shared between solo and hosted co-op. Guests bring no separate progression. Purchased guest health lasts only for the current session.
- Changing roadblocks must always preserve at least one drivable truck route home.
- Navigation uses a rough camp map and readable road signs, with no live dinosaur markers.
- Optional contracts appear as three flyers on a corkboard. Choose at most one of the three.
- Starter equipment handles small prey. Large dinosaurs are possible but hard to kill and extremely slow to haul without appropriate upgrades.
- Minor truck rolls self-correct; severe rolls require winch recovery.
- Repeated teammate revives are allowed without an added penalty beyond rescue risk.
- All downs enter spectator mode. When no one survives, the hunt ends and a day is consumed.
- Final quota failure resets money, upgrades, equipment and truck improvements. Settings and non-power unlocks may persist.
- Dead players can speak to living crew; spectator speech does not produce dinosaur hearing events.
- Concealment is communicated through an explicit visibility meter, in addition to the requested HUD.
- Gunfire attracts nearby animals with species-specific investigation/reactions.
- Solo faces the same threats as co-op and is balanced through solo equipment rather than fewer/weaker dinosaurs.
- Some nights should be quiet; major night events feel uncommon.

## December 13 — camp rejection and forest enclosure

- The user rejected camp.glb. Preserve its original source, exclude its generated compound from the playable scene/build, and keep its old authoring entry disabled. Continue with the existing camp layout until a replacement is designed.
- The map needs a visual border of trees and jungle/undergrowth. Use dense layered redwood/conifer silhouettes outside the playable routes, preserve road and extraction clearance, and keep distant dressing free of individual physics and lights. This does not establish a finished playable boundary or final terrain art.

## Orbital extraction, December 13

The ship shop replaces the daytime yard. The hunt clock starts on landing. A crew member sits in one of four seats and holds E on the overhead screen. If survivors are missing, allow 30 seconds to board before leaving them behind. The pod and the square cargo launcher are separate. The truck must unload and move clear. The red button folds the pad into a box and fires it into orbit. Anyone on it at activation dies.

## December 13 - Spectating and controls review

- Players joining during an expedition, including the departure warning, spectate until the next deployment. Their connection does not count toward boarding or crew survival.
- Spectators follow a living teammate's first-person view. Left and right mouse buttons cycle through surviving teammates.
- Seth put the radial wheel on hold pending a review of current bindings. See controlsHandoff.md. No new wheel behavior is approved.

## December 13 - Shared truck

- The crew shares one recovery truck. The forest must have no additional trucks, including static wrecks, and no leftover collision shapes from them.

## December 13 - Encounters and recovery

- Space jumps on foot and keeps hand grip. The same binding stands from a chair and brakes in the cab. Tap Use on a body to toggle pulling, hold Use to attach the winch.
- Raptors and Compys can leap. Raptors freeze when spotted and can break into attack or retreat. Compys mob and scratch, so more attackers deplete health faster. T. rex bites. Pachys defend a territory cautiously. Parasaurolophus herds stampede or flee.
- An Iguanodon approaching from behind gives a brief, silent chance to turn before a lethal grab. No on-screen text or dedicated warning sound reveals it.
- All downs immediately enter spectator mode. This supersedes timed field revives. Return a dead crewmate's body via the cargo launch pad to revive at the pod with 1 HP. Unrecovered crew return to the ship with 1 HP after successful extraction. Players can buy health at the ship shop after the day ends.

- Small animals crouch in cover and Raptors stalk low. Large dinosaurs use trees or terrain when the cover fits. An Iguanodon can stand upright behind a trunk and peek around the edge. Keep genuinely exposed body parts visible.
