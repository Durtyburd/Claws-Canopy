# Dinosaur AI, hiding and noise direction

Updated 2026-12-12. Design and code assessment only; behavior below is not implemented unless explicitly marked current.

## Confirmed player direction

White light provides better human visibility but makes players easier for dinosaurs to see. Red light is less noticeable to dinosaurs, not invisibility. Crouching and grass lower visibility. Physical cover matters: objects, tree trunks, and spaces beneath the truck and abandoned vehicles. The user wants a Shift movement into low clearance, dinosaur hearing driven by proximity chat, and a chaotic hunting experience with genuine hiding/counterplay.

Preserve these light rules. Species reactions can vary within them, but do not invert them or make all lights equally detectable. Proximity chat is now a requested feature; networked crew size, transport/provider, and host policy still need definition.

## Actual existing behavior

| Script | Current behavior relevant to hiding | Required change |
|---|---|---|
| PlayerVisibility | Crouch 0.5x; still 0.7x; sprint 1.4x; grass crouched 0.15x, standing 0.6x; red 1x, white 1.5x; multipliers combine and clamp | Preserve relative rules; distinguish posture, concealment, light exposure and actual cover |
| DetectionUtils | Visibility-scaled distance; no sight ray, field of view or cover test | Shared physical sight queries with sensible observer/target anchors and configurable obstruction masks |
| EnemyAI | Aggressive proximity attacks can bypass detection; chase uses live player position | Require attack reach/obstruction checks and perceived target state |
| RaptorPack / RaptorAI | Pack detects once then hunts until distance disengagement; orbit/strike target live player; aim dodge is an angle check | Shared last-known evidence, search/peek behaviors, obstruction-aware strikes and aim reactions |
| TRexAI | Poorer scalar eyesight plus movement-based vibration detection; alert/charge/cooldown continue tracking live player; bite/stomp use distance | Separate sight, sound and vibration evidence; stop exact tracking after evidence expires; validate bite and define stomp propagation |
| PteranodonAI | Rechecks distance detection while alerting/diving, moves directly by Transform, grabs near chest-height target | Overhead sight/attack clearance, collision-safe dives, cover-aware abort; no grabs through a roof/truck |
| ParasaurolophusAI | Detection starts nest alert, later defense follows live player within nest-related distance rules | Defend last observed intrusion without knowing a hidden player's current position; return to eggs after search |
| PachycephalosaurusAI | Rechecks detection during wind-up; commits charge to a fixed point, then recovery; hit uses distance | Preserve commitment and warning, add collision/contact checks and cover outcomes |
| IguanodonAI | Once provoked, stalks live position; uses player transform horizontal view cone without obstruction test | Retain unsettling stalking while limiting knowledge; compute actual player-camera visibility with occlusion for look reactions |

The maxHearingDistance fields inspected configure AudioSource.maxDistance for dinosaur sound playback. They are not AI listening ranges. No proximity voice implementation was found in inspected custom scripts or Packages/manifest.json.

Current crouching changes controller height but has no overhead clearance check before standing. Shift currently belongs to sprint; no low slide/crawl system exists. The existing controller is a CharacterController, not a player ragdoll controller.

## Perception contract

Separate four concepts: evidence received, estimated target location, confidence/suspicion, and whether the animal can physically reach or hit that target.

1. Sight: range/cone broad phase, then rays to posture-aware player sample points from species eye anchors. Solid cover blocks sight. Partial exposure builds suspicion according to distance, motion, posture, grass and light. Trigger volumes and decorative grass should not accidentally become solid walls.
2. Hearing: event-driven footsteps, gunshots, voice activity, engine, winch and impacts. Store source location, intensity, category and age. Apply distance and coarse obstruction attenuation; do not require visual line of sight for hearing.
3. Memory: observations update a last-seen/heard location with timestamps. After sight breaks, pursue that location or investigate a noise, search briefly, then disengage unless new evidence arrives. Hidden player transforms must not silently refresh pursuit destinations.
4. Attack eligibility: visual loss does not cancel every committed attack, but contact/reach tests must stop bites and grabs through geometry. Explicitly decide which AoE effects can propagate around/through cover.

Damage may cause a flinch or investigation of the apparent attack origin; it must not automatically grant permanent knowledge of the shooter's live location. Pack alerts transmit evidence, not magical current coordinates.

## Physical hiding rules

- Trees, rocks and objects need colliders consistent with visible cover. Use several target samples so a narrow trunk only hides what it physically covers.
- Grass concealment scales with posture and motion. Nearby exposure and noise can still reveal a player; crouching in grass is not immunity.
- Under-vehicle hiding requires usable collision geometry and clearance, not a trigger granting invulnerability. Use a simplified chassis collider that leaves real space below the vehicle; a solid enclosing box would block entry.
- Prototype sprint + crouch as the low-slide gesture, retaining Shift for sprint. Treat the user's Shift intent as a requirement to resolve through input design; confirm the final binding before replacing current controls. Provide rebindable slide/crawl and toggle/hold options.
- Movement needs low posture/capsule geometry, camera positioning, entry clearance, overhead stand-up tests, and valid exits. Stay low if blocked. Define sliding versus slow crawling separately.
- First use parked vehicles; test occupied hiding spaces against driving, crushing, wheels, cargo and physics transitions before enabling movement over a player.
- A dinosaur that watched someone crawl beneath a truck can inspect that area and nearby exits. One that lost them earlier searches from its last evidence. Neither attacks through solid chassis geometry.
- Large dinosaurs cannot automatically enter player-sized gaps. Reach, body size and traversal vary by species. Do not make every dinosaur invalidate every hiding method.

## Proximity voice as gameplay noise

Build a shared NoiseEvent interface first, then connect the chosen voice system. Feed transmitted voice activity/loudness and speaker position, not speech transcription or stored recordings. Respect push-to-talk, mute and voice activation: audio not transmitted into the game must not alert dinosaurs. Provide input calibration and test fan/keyboard/background noise.

Host/server evaluates AI hearing from bounded voice events; do not emit events per audio sample or trust arbitrary client locations/intensities. Distance, attenuation and temporal smoothing determine suspicion; initial hearing points to an approximate source rather than guaranteeing instant sight. Audio accessibility options and text/communication alternatives should be considered without promising identical mechanics before testing.

No voice provider/package has been selected, installed or evaluated. Prototype the hearing path with synthetic noise events before relying on microphone/network integration.

## Species personalities to prototype

- Raptors: curious, coordinated search around cover and escape routes; calls share recent sightings. Keep feints and short strikes.
- T-Rex: slow threatening investigation, strong response to loud machinery/footsteps, poor precise sight; retain committed danger with escape windows.
- Pteranodon: exposed clearings and open-road targets are vulnerable; actual overhead shelter prevents a dive path.
- Nest guardian: warns, defends territory, and eventually prioritizes the nest over pursuit.
- Pachy: loud wind-up, committed charge and exaggerated knockback; missing creates recovery time and comic outcomes.
- Iguanodon: unsettling retreat and return after provocation; camera/cover-aware stalking without permanent wall tracking.

These are proposals. Keep the tone dangerous and chaotic through physical mishaps, distinct creature rules and imperfect plans; avoid randomness that makes hiding unreliable or kills unavoidable.

## Implementation order and evidence

1. Instrument current perception and build an isolated hiding yard: tree, rock, grass, chassis opening and overhead shelter. Draw sight rays, remembered locations, suspicion and noise radius in Editor debug mode.
2. Implement shared sight/evidence/memory with generic EnemyAI. Verify behind/around cover, crouch/standing, red/white, camera samples, and close-range blocked attacks.
3. Add low movement and safe stand-up with a parked truck/wreck. Test capsule radius limits, slopes, exits and attempted stand-up beneath chassis.
4. Convert pack hunting and each species state machine, preserving each creature's identity and committed attack rules.
5. Add event-driven hearing for actions, then proximity voice and multiplayer authority validation.
6. Integrate night hunting/recovery and test sensory load, readability, combined performance and chaotic group situations.

Acceptance scenarios: break sight and relocate without silent tracking; speak while hidden and provoke investigation; hide quietly under a vehicle without getting bitten through its body; expose head/feet and be discoverable; prevent standing into geometry; avoid pteranodon grab through shelter; distinguish red/white exposure; test simultaneous players and pack alerts; verify stale evidence expires. Record failures and tuning values rather than claiming these behaviors from static inspection.

Ownership: Hunt & Dinosaur owns perception/behavior; Vehicle & Recovery plus Player movement work owns low clearance; UX/Audio owns cues and voice setup; Networking & Persistence owns voice/AI authority; World owns geometry; QA owns the hiding matrix; Lead integrates shared contracts. Assign bounded tasks before implementation.
