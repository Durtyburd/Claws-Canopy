# Recovery prototype

## Hosting and saves

Choose Host, then one of three slots. A new slot starts in the ship shop. A used slot resumes its latest shop checkpoint. Any slot can be played solo or with friends. Join connects to another host without touching your local slots.

The host saves after day settlement and purchases. If the game closes during a hunt, reopening the slot resumes the previous shop checkpoint. Host health, cash, quota, day, cycle and delivery and purchase records are saved. Guests keep their purchased health for that session only. Local saves live under `Application.persistentDataPath/HostSaves` on this computer. Steam Cloud and Steam account separation are pending.



This is the first isolated implementation slice, not the finished map or production gameplay. Original scenes, species AI, controller prefabs and build-scene settings remain separate.

## Leaving the pod

Choose Host Game for solo. In the orbital shop, press N to land in the forest. The shuttle hatch is open when you arrive. Walk straight out with W. If you sat down in a chair, press Space to stand first. Holding E at the screen starts departure back to orbit.

## Run it

- Windows build: `Builds/RecoveryPrototype/ClawCanopyPrototype.exe`.
- Unity: open `Assets/Scenes/RecoveryYard.unity` or the generated `Assets/Scenes/LoggingForestBlockout.unity`, enter Play Mode, then choose Host.
- Host supports solo or up to four connections. For local/LAN joining, launch another instance and enter the host address; `localhost` joins a host on the same PC. No Steam lobby or internet traversal is included.

## Controls and loop

The controls below use the defaults. Open **Esc → Settings → Key Bindings**, click an action, then press its new key. Choosing a key already in use swaps the two actions. Esc cancels capture. **Restore Default Keys** resets the keyboard layout without changing sensitivity or volume. Mouse controls, menu navigation and developer shortcuts stay fixed.

Follow the main road from camp to the split redwood. Turn left at the west logging spur, slow down between the boulders, then park before the fallen timber. The gap leads to a small hunt on foot. To recover a kill, tap E while aiming at the body. Turn away and walk toward the truck. Tap E to drop, or aim at the body and hold E to transfer to the winch. If the body catches, reposition and pull lengthwise through the opening.

| Input | Action |
|---|---|
| WASD / mouse | Walk and look; drive/steer while seated |
| Shift | Sprint |
| Hold V | Grab a nearby carcass, turn away and walk to pull it. Release to drop the grip. |
| Hold C | Low crouch; stand only when overhead space is clear |
| F | Toggle flashlight on foot or headlights while driving |
| Middle click | Switch red/white, even with power off |
| Scroll wheel | Up narrows the beam for reach. Down widens it for close work. The setting eases smoothly and persists when powered off. |
| Left mouse | Prototype hitscan weapon, during an active expedition |
| E | Enter or leave the truck. Tap on a carcass to grip, tap again to drop. Hold for 0.45 seconds on the body to hook the winch. |
| Space on foot | Jump. You keep your grip while pulling. |
| Hold R near truck | Reel the hooked body; truck must be stopped |
| T near truck | Secure a close body |
| G near truck | Release hook or unload latest cargo |
| Space while driving | Brake |
| N aboard the ship | Deploy inside the landed pod. The 20-minute clock begins here. |
| E on a pod chair | Sit. Space gets you up again. |
| Hold E on the overhead screen | Fill the meter for two seconds. Release or look away to reset. |
| E on the red cargo button | Launch unloaded bodies after the truck clears the square. Anyone still on the pad dies. |
| J at base | Prototype free flashlight/truck charge and nearby truck repair |
| B on the ship | Prototype $40 healing purchase; not the final upgrade system |
| Escape | Toggle the field menu or return from a submenu. The hunt clock continues, including when hosting alone. |
| Arrow keys and Enter | Highlight and open a field menu entry. Use the mouse to adjust volume or sensitivity and to confirm leaving. |
| F5 (development host) | Spawn/cheat menu: targets/corpses, healing, god mode, charge/repair and recovery |
| Double-tap Space on foot (development host) | Toggle flight; WASD/look, Space up, Ctrl down, Shift faster |

Development controls are implemented in `PrototypePlayer.Development.cs`; the Windows rebuild succeeded, and host flight/spawn checks passed. Standalone menu/keyboard verification remains open. Host authority and development-build gating are checked on the server. Flight has no collision; leave solid geometry before disabling it. World spawns are capped at 24 and use registered placeholder definitions, not unconfigured source GLBs. F5/Escape restores cursor state; menu input does not shoot the weapon.

Start a night, drive up the road, shoot a target, hook its body, reel and secure it, then stop near the middle of the striped pad. Press G once per load and drive clear. Check the crew is clear before pressing the red switch. Delivery pays; killing does not. Truck supports three small cargo bodies OR one large tow. Other crew can operate the winch nearby. Cash purchases leave quota credit intact.

The green grass test volume reduces visibility. Solid rock/tree/low-roof geometry blocks the prototype creature's sight. These tests do not yet convert the existing species AI. Nighttime redwood trunks and vegetation are blockout geometry rather than final environment art. The separate generated forest includes a river and two road bridges. Sloping banks lead into the river. The flashlight loses reach underwater and the view turns murky at eye level. The prototype allows walking on the bed. Swimming and vehicle recovery remain pending.

When every survivor is seated the completed hold departs immediately. Otherwise the pod broadcasts a 30-second warning. Boarding everyone ends that wait early. Emptying the pod cancels the warning. Anyone without a seat at departure is lost. The hunt deadline still applies. Unlaunched bodies earn nothing.

## Implemented boundaries

- Server-owned player movement, truck physics, cargo claims, damage, night timer and ledger; clients send bounded input requests.
- Remote truck/cargo physics are kinematic and consume server transform snapshots.
- Simple provoked targets exercise obstruction-aware sight, contact damage and knockback. Existing package raptor/iguanodon targets now have a first host-owned jointed corpse setup; remote poses, large towing and player ragdolls still need verification. See `Docs/RagdollPrototype.md`.
- Quota is checked after three nights with configurable values. Missing the final quota restarts the current run with starter funds. A wipe consumes a day and forfeits cargo still in the field.
- Expiry/wipe discards every unpaid body, including one parked at base outside the delivery bay. Delivered receipts remain credited. This is the prototype's explicit unpaid-haul rule.
- Downed players immediately spectate. Aim at a fallen teammate and tap E to pick them up. Tap E again to drop them on the cargo pad. Move clear and launch to revive them at the pod with 1 HP. Rescues earn no cash or quota credit.
- After successful extraction, unrecovered players return to the ship with 1 HP. Press B at the ship shop to spend $40 of shared cash on 25 HP for yourself, up to 150 HP. E and B are the default bindings.

## Still pending

Supplied GLB importer/visual integration, rig repair and animations, all-character ragdolls, original species perception migration, sound/voice hearing, Compsognathus coordinated carrying, final map/river, road/terrain tuning, truck suspension/wheel art, final shop upgrades/items/charging stations, contracts/bonuses, Steam Cloud, Steam joining, host loss/reconnect policy, accessibility polish and measured performance targets.

No model is considered gameplay-ready from file metadata alone. See [RIGGING_STATUS.md](RIGGING_STATUS.md).

## Verification tools

Unity menu `Claw & Canopy > Prototype` provides asset/ledger validation, host recovery smoke and a dedicated prototype build. Scene generation refuses to overwrite an existing recovery scene. Build uses an explicit scene list and leaves normal build settings intact.

The host smoke actually starts Mirror, checks spawn/night start and truck movement, kills and secures a target, unloads and requests a pad launch, and checks duplicate receipt rejection. It does not establish multi-client latency behavior, all cargo sizes, or long-route physics stability. Quota NUnit source tests were also executed using Unity's bundled compiler/Mono and cached NUnit; Unity Test Runner discovery is not yet configured.

Validation results and remaining manual checks are recorded in `IMPLEMENTATION_STATUS.md`. Development code is grouped under `Assets/Scripts/Prototype`, `Vehicles`, `Recovery`, and `Economy`, with editor tools under `Assets/Editor/Prototype`.

## December 13 supplied roster update

The development shortcut still uses -csdev. F5 now offers named living/corpse spawns for Raptor, Iguanodon, Parasaurolophus and T. rex; leave open ground ahead, especially for large bodies. All use supplied model derivatives on prototype animated/physical rigs. The supplied camp was rejected and is excluded from the scene. Normal first-person ownership hides the local crew body; this is not a missing player model. Player hands, crouch/seated poses and player ragdolls are not finished.


## Forest wildlife

Open Contract from the field menu at camp to choose one of three optional sightings. Areas are last known locations. The crew earns a bonus on the first matching delivery. Wildlife resets between nights. Some species start in familiar areas.

Raptors and T. rex seek meat. Iguanodon and Parasaurolophus graze. Pachy is an omnivore and Compy a scavenger, both able to eat plants and meat. These are gameplay diets. A predator kill starts at 75% value and each meal costs another 15 percentage points.
