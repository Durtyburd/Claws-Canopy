# Recovery prototype

## Hosting and saves

Choose Host, then one of three slots. A new slot starts in the ship shop. A used slot resumes its latest shop checkpoint. Any slot can be played solo or with friends. Join connects to another host without touching your local slots.

The host saves after day settlement and purchases. If the game closes during a hunt, reopening the slot resumes the previous shop checkpoint. Host health, cash, quota, day, cycle and delivery and purchase records are saved. Guest health is not saved. Purchased health carries into the next hunt and resets on return to the shop. Local saves live under `Application.persistentDataPath/HostSaves` on this computer. Steam Cloud and Steam account separation are pending.



This is the first isolated implementation slice, not the finished map or production gameplay. Original scenes, species AI, controller prefabs and build-scene settings remain separate.

If the host sees **Save failed. Retrying.**, keep the session open and check free space and folder permissions. The game retries the checkpoint after five seconds and then every 30 seconds. Closing the session before the warning clears can lose unsaved progress. A retry only writes the checkpoint and never repeats the purchase.

## Listening in the forest

Both Windows prototype shortcuts include spatial footsteps for ordinary dinosaur movement. Listen for steps within 30 metres. An animal can fall silent as it stalks, takes cover or prepares an ambush. The Iguanodon gives no dedicated warning. Use the master volume in the field menu to adjust the mix.

## Leaving the pod

Choose **Host Game** and a save slot for solo play. With the default keys, press **N** in the orbital shop to land in the forest. Walk straight out through the open hatch with **W**. If you're seated, press **Space** to stand first.

To return to orbit, tap **E** on a pod chair to sit. Look up at the overhead screen and hold **E** for two seconds. Releasing the key, looking away, standing up or opening a menu resets the hold.

## Run it

- Windows build: `Builds/RecoveryPrototype/ClawCanopyPrototype.exe`.
- Unity: open `Assets/Scenes/RecoveryYard.unity` or the generated `Assets/Scenes/LoggingForestBlockout.unity`, enter Play Mode, then choose Host.
- Host supports solo or up to four connections. For local/LAN joining, launch another instance and enter the host address; `localhost` joins a host on the same PC. No Steam lobby or internet traversal is included.

## Controls and loop

The controls below use the defaults. Open **Esc → Settings → Key Bindings**, click an action, then press its new key. Choosing a key already in use swaps the two actions. Esc cancels capture. **Restore Default Keys** resets the keyboard layout without changing sensitivity or volume. Mouse controls, menu navigation and developer shortcuts stay fixed.

If you remap keys, follow the HUD prompts. **Interact / board / launch** (E) also handles grip, hooking and crew rescue. **Drag body** (V) is a separate hold control for carcasses. **Jump / Brake / Stand** (Space) changes with your position on foot, in the truck or in a pod chair.

Follow the main road from camp to the split redwood. Turn left at the west logging spur, slow down between the boulders, then park before the fallen timber. The gap leads to a small hunt on foot. To recover a kill, aim at the carcass and tap E to grip it. Walk away from it toward the truck, facing either direction. Tap E to drop, or aim at the carcass and hold E for 0.45 seconds to transfer it to the winch. If the body catches, reposition and pull lengthwise through the opening.

| Input | Action |
|---|---|
| WASD / mouse | Walk and look; drive/steer while seated |
| Shift | Sprint |
| Hold V | Grip a nearby carcass while held. Walk away to pull it. Release V to drop it. |
| Hold C | Low crouch; stand only when overhead space is clear |
| F | Toggle flashlight on foot or headlights while driving |
| Middle click | Switch red/white, even with power off |
| Scroll wheel | Up narrows the beam for reach. Down widens it for close work. The setting eases smoothly and persists when powered off. |
| Left mouse | Prototype hitscan weapon, during an active expedition |
| E | Enter or leave the truck. Tap on a carcass to grip, tap again to drop. Hold for 0.45 seconds on the body to hook the winch. |
| E on a fallen teammate | Tap to pick them up. Your next tap puts them down, even if you aim at the launch button. |
| Space on foot | Jump. You keep your grip while pulling. |
| Hold R near truck | Reel the hooked body; truck must be stopped |
| T near truck | Secure a close body |
| G near truck | Release hook or unload latest cargo |
| Space while driving | Brake |
| N aboard the ship | Deploy inside the landed pod. The 20-minute clock begins here. |
| E on a pod chair | Sit. Space gets you up again. |
| Hold E while seated in the pod | Look up at the overhead screen and hold for two seconds to request departure. |
| E on the red cargo button | Launch loose specimens or rescue fallen crew on the pad. Move the truck completely clear first. **A launch kills anyone still alive on the pad.** |
| J at base | Prototype free flashlight/truck charge and nearby truck repair |
| B on the ship | Buy up to 25 HP for yourself with $40 of shared cash. The shop shows the exact amount up to 150 HP. |
| Escape | Toggle the field menu or return from a submenu. The hunt clock continues, including when hosting alone. |
| Arrow keys and Enter | Highlight and open a field menu entry. Use the mouse to adjust volume or sensitivity and to confirm leaving. |
| F5 (development host) | Close the field menu first, then press F5 for spawning, god mode, vitals, truck repair, charging and recovery. F5 or Esc closes cheats. |
| Double-tap Space on foot (development host) | With menus closed, press Space twice within 0.3 seconds to toggle flight. Put down any teammate first. Use your movement keys and mouse to fly, Space to rise, Left Ctrl to descend and Sprint (Left Shift by default) to fly faster. |

The flight shortcut and vertical controls stay on physical Space and Left Ctrl even if you remap jump or crouch. With the default jump binding, the first tap can make you jump. You can also toggle flight with the **Flight** button in F5. **Reset Vitals to 100** sets health, stamina and charge to 100, even if health was higher.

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
- Downed players immediately spectate. To rescue a teammate, go on foot, stop dragging any carcass and turn off flight. Aim at the teammate and tap Interact (E) to pick them up. Tap again to put them down on the cargo pad. Move the truck and all living crew clear, then press Interact at the red button. The launch revives them at the pod with 1 HP, even if there are no specimens on the pad. Rescues earn no cash or quota credit.
- Returning crew normally start the shop at 100 HP. After successful extraction, unrecovered players return with 1 HP. **Buy health** (B) costs the full $40 even at 149 HP, where it restores just 1 HP. At 150 HP the prompt reads **Health full** regardless of cash. Below 150 HP with less than $40, it reads **Need $40 for health**.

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
