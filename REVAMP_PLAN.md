# Claw & Canopy — revamp roadmap

Naming: “Claw & Canopy” is a PLACEHOLDER / working title, not final branding. Keep existing technical paths stable; do not treat a final product name, logo or store identity as decided.

Status: implementation started on user request. Updated 2026-12-12. The first isolated recovery slice is described in [PROTOTYPE_GUIDE.md](PROTOTYPE_GUIDE.md); rig intake and roster-wide ragdoll coverage are in [RIGGING_STATUS.md](RIGGING_STATUS.md). Roadmap items remain planned unless implementation evidence explicitly establishes completion.

## Confirmed scope and ordered delivery

Latest work order: finish and verify the playable Windows build with F5 development spawning and double-Space flight; then prioritize the full forest map blockout with water and driving/hauling routes. The user authorizes free local art tools (including Blender) and suitable free importer packages as needed. Paid assets/services remain outside that authorization. Installation commands must still respect environment permissions. Initial night length is CONFIRMED at 20 minutes (1200 seconds), tunable after playtesting.

Further confirmed decisions: after the forest blockout, integrate the raptor and player models/animations/ragdolls. Truck is electric: driving, lights and winch consume its rechargeable battery. Player upgrades last for the current run and are lost on quota failure. Dead teammate bodies occupy cargo space, creating a tradeoff with dinosaur haul. Compys carry targets away from the crew toward changing nearby locations, not toward a fixed den. Earlier recommendations/open alternatives are superseded by these decisions.

Creative direction confirmed: keep the forest mostly unexplained, with giant trees, wrecks and things watching. Dinosaurs remain recognizable, with unsettling movement and occasional unnatural behavior. Camp/company combines cheap industrial salvage equipment and dry quota humor with retro research terminals/specimen equipment. Include all proposed event families: huge predators crossing roads, eerie silence before coordinated pack hunts, moving herd opportunities, and rare camp power failures. Implement a paced event director with warnings, cooldowns, difficulty budgets and recovery windows; agreement to all event families does not mean simultaneous unavoidable hazards.

The user's latest answers govern earlier proposals and open questions in this document:

- Online co-op for 1–4 players, with solo supported from the beginning. Networking authority work begins with the vehicle/perception prototypes; it is not a later retrofit.
- Nights have a running timer; the crew can return and end the night early. Exact expiry consequences remain open.
- A crew wipe loses the expedition haul and consumes a day; the run continues if days remain. Quota failure consequences remain open.
- The starting truck supports several small dinosaurs OR one large dinosaur. Exact capacity, size classification and loading/dragging rules need prototype tuning.
- The map is an abandoned logging forest with giant sequoia/redwood-like trunks, enormous diameter, high limbs lost in darkness, ferns and other ground vegetation. Road and towing clearance must coexist with substantial physical hiding cover.
- The map must include a river or body of water. A river with truck/load-sized bridges, an alternate crossing and recoverable banks is the proposed layout; exact water type and route remain open. Assess water collision, drowning/submersion rules, truck recovery, AI navigation across crossings and carcass retrieval before final terrain work. Swimming and buoyancy are not implicitly implemented by a water surface.
- Add Compsognathus as coordinated nuisance mobs inspired by the user's gnome reference: run around a player, grab, and carry targets away when enough are attached. EXACT thresholds: 3 to lift a character or a killed small dinosaur; 5 to lift a killed giant dinosaur. Intermediate corpse size classes, transport speed/destination, escape methods and lift/drop timing are not specified yet. This feature follows shared carry/ragdoll state, rather than a separate uncoordinated player movement override.

Compsognathus task breakdown: Hunt owns orbit/approach/grab and group coordinator; Player/Recovery owns carrying state; Creature specialist owns compy rig/animations and target attachment poses; Networking owns authoritative membership, reservations and carrier loss; QA tests exact thresholds, duplicate grab claims, mixed targets, simultaneous winch/pteranodon/vehicle attachment, disconnections and carrier deaths. A compy contributes to one target once. Threshold loss must trigger a defined safe lower/drop transition without indefinite levitation. Proposal: reserve corpses while actively carried and require an explicit contest/transfer rule with the winch. Do not silently steal a secured truck load or teleport hidden players. Target destination and counterplay must be chosen before feature acceptance.
- Downed teammates have a short revive window. Dead players spectate; exact return timing remains to be settled. Solo downing behavior needs a separate rule.
- Raptor and iguanodon models are expected from the user tonight. Inspect when supplied; their skeleton quality is not yet known. Do not promise fixed rig repair time.

Additional confirmed rules (supersede earlier open alternatives):

- When the night timer expires, players outside base die and their expedition haul is lost. Define the base boundary explicitly and visibly; validate it at the authority at expiry. Treatment of unattended cargo outside versus delivered/inside-base cargo needs a precise implementation rule.
- Missing the quota on the final day ends the run. Restart with starter equipment. Which cosmetic/account preferences persist is separate from run progression.
- Dinosaurs can damage the truck and pull players from exposed seats. Define exposed-seat geometry, attack reach and warnings; protect occupants from attacks through solid bodywork. Repair, disabling/destruction and recovery details remain tuning/design tasks.
- Solo gets one self-revive per expedition. Without it, death ends the expedition. Do not count a disconnected co-op crew as solo to grant an extra revive; define eligibility at expedition start and preserve it across reconnects.
- Downed players have a short teammate rescue window. After death they spectate, but teammates can recover their body and revive them at base during the same night. Ordinary next-expedition respawn details and revive costs/timing remain to be specified.
- Every delivered dinosaur has value; accepted contracts provide bonus rewards. Kill, recovery and delivery remain separate states, and delivery is the payout authority.

Lifecycle implementation must distinguish alive, downed, dead/spectating, body recovered, and revived. Authority validates each transition once; synchronize player camera/control, corpse identity, inventory policy and seat occupancy. A player body is rescue cargo, not a sellable dinosaur. Specify capacity and loading priority when it competes with a haul; do not silently add a body as another active player or duplicate inventory on revival. On crew wipe, end the expedition rather than leaving spectators trapped waiting for an impossible rescue. On deadline expiry, do not permit a late revive to bypass settlement.

Remaining tuning decisions are not blockers to baseline/isolated prototyping: quota curve, night length, revive window/cost, explicit base boundary, small-load slot count, player-body cargo capacity, truck damage/repair rules, late cargo handling, next-expedition respawn equipment, and host disconnect policy. Track proposed defaults and test them before treating them as settled.

Delivery order (milestone definitions below remain useful; this order resolves the earlier optional co-op gate):

| Order | Deliverable | Owners | Completion evidence |
|---|---|---|---|
| 1 | Baseline build, canonical scene and asset/tool intake | Lead, Build, QA, Creature specialist | Recorded build baseline; model/import/rig limitations documented |
| 2 | Network authority spike and isolated nighttime recovery/hiding yards | Networking, Recovery, Hunt, World, Lighting | Two clients can interact without conflicting hook/cargo ownership; physical cover behaves correctly |
| 3 | Truck, load capacity, winch and one ragdoll recovery | Recovery, Creature specialist, Physics Review | Hook/reel/haul/secure/deliver trials; reset and stuck cases; no duplicate delivery |
| 4 | Raptor end-to-end integration and shared perception/search/hearing | Hunt, Creature specialist, Networking, UX/Audio | One complete hunt; cover and last-known-position checks; voice noise path evaluated |
| 5 | Timed expeditions, quota, downed/revive/death/spectate and wipe settlement | Economy, Player/UX work, Networking | Success, deadline, revive and wipe scenarios settle exactly once |
| 6 | Logging-forest route, camp, iguanodon integration and readable night lighting | World, Lighting, Creature specialist, Hunt | Full hunt/haul route supports required load and genuine hiding methods |
| 7 | Checkpoint saves, tuning, performance and packaged 1–4 player slice | Persistence, QA, Performance, Build | Full quota cycle; reconnect/host policy exercised; safe reload; measured performance |

Some isolated work can run concurrently, but shared scenes/prefabs have one writer. Use placeholders so missing creature art does not block physics or perception proof. Expand other species and content after the slice passes.

Agent ownership and recurring work: [PROJECT_AGENTS.md](PROJECT_AGENTS.md).

Detailed existing-AI assessment and confirmed light/physical hiding/proximity-voice direction: [AI_STEALTH_DESIGN.md](AI_STEALTH_DESIGN.md). This supersedes earlier suggestions that red-light effectiveness was an open design question: white improves seeing and increases noticeability; red is less noticeable. Add the hiding/perception test yard to early prototyping alongside recovery.

## Product direction

Confirmed by the user: a Lethal Company inspired quota loop; hunts generate loot; players travel in a tow truck, connect a winch to a dead dinosaur, recover it, and return it to a base delivery area inspired by R.E.P.O.'s extraction bin.

Core promise: choosing where to kill a dinosaur matters because the body must physically get home. Hunting, recovery, and transport should each create decisions and memorable trouble.

### Confirmed atmosphere and world direction

The user further specified a nighttime forest, enough space to drive, trees, real dangers, a larger role for lighting, improved dinosaur AI, and creepier dinosaurs. Replacement models are likely, but no particular assets or purchases have been selected.

These requirements shape the first slice, rather than being decoration added after the loop:

- World & Level: establish a connected, drivable road network through wooded areas, with recovery clearings and deliberate bottlenecks. Validate turns and overhead/side clearance with the truck and largest supported load. Preserve dense forest away from the road and use it to conceal threats. Hazards must remain readable and offer counterplay; unavoidable vehicle traps are not difficulty.
- Lighting & Atmosphere: prototype headlights, personal lights, and truck work lights in the recovery test scene. Give each a useful purpose: navigation, searching, and working while exposed. Test silhouette readability, shadows, glare, and visibility from the driver's seat and winch position. Light should change decisions; battery/fuel limits and light-attracted predators remain hypotheses to test.
- Hunt & Dinosaur: revise perception to account for occlusion, light exposure, sound, and last-known position. Define species-specific investigation, searching, stalking, commitment, and disengagement rather than universal pursuit. Light reactions should be species-specific and communicated; do not preserve the current red-light safety assumption without testing it.
- Threat design: prototype dangers during driving, scouting, fighting, and loading. Use warning sounds, partial silhouettes, tracks, or movement to make danger learnable. Decide and communicate whether the truck offers protection, can be damaged, and how occupants can escape; it must not accidentally trivialize every encounter.
- Creature Art & Animation: define a visual direction using silhouettes, scale, restrained motion, unsettling idle behavior, sounds, and lighting tests. Assess existing models before replacing them. Validate candidate rigs, animations, materials, licensing, colliders, hitboxes, carcass proxies, hook points, and performance. Test one replacement species end to end before converting the roster; do not bind gameplay definitions to a particular art prefab.

Add a nighttime recovery scenario to M1: drive to a body through trees, illuminate the loading area, attach and recover it while a readable threat approaches, then return. Assess visibility and tension alongside physics stability. Use placeholder creature art until the recovery geometry and scale are stable, while testing one representative creepy creature early.

Acceptance for the polished slice includes readable roads and controls at night, working cover/occlusion, intelligible threat cues, and a deliberate reason to choose among light sources. Profile the combined cost of headlights, work lights, shadows, foliage, AI, and cargo. Darkness should create uncertainty while preserving essential navigation and interaction readability.

Everything below that goes beyond that description is a recommendation, not a settled user decision.

## Recommended session loop

### Additional confirmed mechanics: contact, shop and charging

The user requires dinosaurs to physically impact players, purchasable player power-ups and equipment/items, and rechargeable flashlights and truck power. The exact truck propulsion/energy model is not yet chosen; do not assume charging means an electric drivetrain rather than onboard systems.

- Contact: replace distance-only damage with authored attack contact/reach checks and physical reactions. Define species-specific shove, knockdown, launch and grab behavior; separate damage, impulse and reaction thresholds. Living collision, committed attacks, moving vehicle contact and ragdolls need distinct rules. CharacterController movement requires explicit impulse handling or a coordinated ragdoll transition; colliders alone do not establish a convincing impact. Prevent repeated damage every physics tick, hits through cover, and small incidental overlaps launching players. Apply hit/reaction authority on the host.
- Shop: support player upgrades and usable equipment. Proposed initial upgrade categories are health, stamina, carrying/handling strength and battery capacity; specific products, stacking limits, prices and whether upgrades last a run or longer remain open. Define eligibility and effect application separately from UI and inventory. Purchases must charge once, cannot spend below zero, and do not reduce earned quota credit. Do not sell upgrades that remove all counterplay or hiding tension without playtest evidence.
- Charging: flashlight and truck power have explicit capacity, consumption, remaining-charge feedback and base charging interactions. Distinguish driving, headlights and work-light loads once the power model is selected. Prototype visible chargers at camp; charge rates, portable batteries, field recovery and item/upgrade effects are tuning/design tasks. Avoid a flat truck creating an unexplained unrecoverable softlock; specify the rescue or loss rule. No consumption numbers or depletion behavior is approved yet.
- Sequence: include one representative physical dinosaur hit in early AI/recovery tests. Add a minimal shop with one upgrade and one usable item plus flashlight/truck charging before calling the quota slice complete. Defer a large catalog until the economy and battery pressure can be measured.
- Ownership: Hunt owns attack windows/contact semantics; Player movement and Recovery own reactions/collision integration; Creature specialist supplies animation/contact timing; Networking validates hits/purchases/charge; Economy owns upgrade definitions and prices; UX/Audio supplies readable feedback. QA covers repeated contacts, obstacles, revive/ragdoll transitions, stacking/purchase duplication, charge synchronization, reload and empty-battery recovery.

1. At base, inspect quota, deadline, hunt board, truck, and supplies.
2. Choose a hunt and route; prepare equipment.
3. Drive out, locate a target, and choose a recoverable kill location.
4. Kill the target. A kill creates cargo; it does not pay money.
5. Carry the hook to the body, attach, reel in, and secure or tow it.
6. Choose between returning and risking another hunt.
7. Deliver the body to the processing bay for a visible payout breakdown.
8. Purchase supplies/upgrades and end the day. Settle the quota at its deadline.

Recommended economy: ordinary carcasses retain value; contracts add a bonus for requested targets. Maintain separate spendable cash and quota credit so purchases do not reverse quota progress. Begin with species/size pricing. Add condition, spoilage, fuel, or extensive repair costs only after the basic loop is enjoyable.

## Existing foundation and migration

- Unity 6000.3.11f1, URP, new Input System, Cinemachine, AI Navigation.
- Reuse movement, stamina, health, visibility modifiers, IDamageable, species behaviors, and appropriate art.
- Existing deaths add Harvestable for instant money and schedule body destruction. Replace these paths across every species; preserve recoverable bodies and remove kill/harvest payouts from the new loop.
- DetectionUtils currently uses visibility-scaled distance without line-of-sight checks. Implement and verify obstruction-aware detection for dependable stealth.
- Inventory and pickups exist, but pickups and harvestables independently read E. Introduce one targeted interaction resolver for hooks, bodies, truck, items, and base controls.
- Mirror and Steamworks are present; current custom gameplay assumes one local player. Co-op is a significant migration, not a toggle.
- Notes identify GameScene as the main map; build settings currently include SampleScene only. Audit prefab inheritance and select one canonical playable scene before integration.
- No truck/winch system or complete quota/progression system was found in the inspected custom code.
- Initial assessment was static inspection, not playtesting or a verified build. Git status was blocked by repository ownership checks; do not infer that the worktree is clean.

## Milestones and acceptance gates

### M0 — establish the baseline

Owner: Lead/Integrator with Build and QA.

- Record current playable scene, controls, errors, prefab dependencies, and a packaged-build baseline.
- Preserve the reference scene and create a separate recovery test scene.
- Resolve repository ownership with the user/environment as needed; inspect existing changes before editing shared assets.
- Decide solo/co-op scope before production vehicle architecture. Define representative minimum hardware and measurable frame/physics budgets.

Exit: project opens, intended scene builds and runs, existing issues are recorded, and the test scene is isolated.

### M1 — prove recovery before expanding content

Owner: Vehicle & Recovery; World handles a small test route.

- Prototype one truck with entering/exiting, driving, braking, reversing, and a readable loading area.
- Implement hook stowed/carried/attached, reeling, blocked, secured, and release states.
- Start with simple rigidbody carcass proxies and a visual cable. Evaluate a constrained pull model before complex joints; add one representative dinosaur ragdoll to the early recovery proof, then expand after stable hauling. Full rope simulation remains deferred.
- Test two cargo size classes. Loading versus dragging is a prototype choice to evaluate, not a fixed requirement.
- Define cable range, valid attachment points, blocked pulls, cargo limits, and when driving is safe.
- Include manual detach, hook reset, truck recovery, safe vehicle exit, and out-of-bounds cargo handling.
- Build a delivery bay that accepts a valid body and removes it exactly once.

Exit: repeatedly hook, reel, transport, and deliver both sizes through turns, slopes, obstacles, and recovery/reset cases without unstable physics or lost progression. Log repeat count and failures. Establish whether this interaction is enjoyable before adding systems.

### M2 — connect one complete hunt

Owner: Hunt & Dinosaur; Lead integrates with Recovery and Economy.

- Create a shared carcass lifecycle and convert one species from immediate harvesting to recoverable cargo.
- Give each body a stable ID, species, size/mass profile, value, attachment metadata, and delivery state.
- Add one hunt/contract with clear target and completion conditions.
- Keep hunt killed, recovered, and delivered states distinct. Validate spawn and route feasibility.
- Add inspection and targeted prompts, delivery receipt, and essential audio/visual cues.
- Remove or isolate legacy harvesting paths that could bypass delivery, including eggs if included.

Exit: a player can leave base, find and kill a target, recover the actual body, return, and receive one correct payout in a packaged build. Killing alone and repeated bay entry do not pay.

### M3 — quota cycle

Owner: Economy & Progression with UX.

- Implement base preparation, expedition, return/day settlement, quota success, and failure/restart states.
- Put quota targets and day counts in configurable data; three days is an initial tuning proposal.
- Add a minimal supplies/shop screen only where it supports a useful decision.
- Define day-end/deadline rules, late deliveries, death penalties, and exactly what resets on failure.
- Ensure a broke player can still begin a viable hunt; avoid truck/equipment softlocks.

Exit: complete and fail a full cycle; verify spending preserves quota credit and rewards cannot be claimed twice. A new player can understand what to do next from the game.

### M4 — authority gate if co-op is chosen

Owner: Networking & Persistence with Recovery and QA.

Do an early two-player technical spike alongside M1 if co-op is intended. Do not finish a solo architecture and assume networking can be added cheaply.

- Host/server owns vehicle and cargo physics, attachments, dinosaur health, delivery, money, quota, clock, and purchases.
- Clients request actions; validate distance, state, and eligibility at the authority.
- Handle driver/passenger roles, simultaneous hooks, joining/leaving, carried players, and safe vehicle exits.
- Define host loss policy explicitly; host migration is deferred unless separately selected.

Exit: two players finish a hunt and delivery. Concurrent interactions cannot duplicate cargo or payout; disconnects during recovery have defined results. If solo is chosen, explicitly mark this milestone out of scope.

### M5 — save reliability and a polished vertical slice

Owners: Persistence, World, UX; QA validates.

- Save versioned campaign state at safe checkpoints, initially delivery and day settlement. Use atomic replacement and a backup/fallback policy.
- Persist run seed, day/quota, cash, purchases, hunt progress, delivery receipts, and supported pending cargo state. Do not begin with arbitrary snapshots of active physics joints.
- Create one short forest route with recognizable landmarks, alternate recovery choices, readable road edges, and base clearance.
- Add a second cargo class/species, clear encounter warnings, onboarding, and accessible controls/feedback.
- Profile truck + cargo + nearby AI + foliage together on the agreed hardware. Optimize measured bottlenecks.

Exit: full quota cycle in a packaged build, safe reload without duplicate/lost credit, handled interrupted/corrupt saves, understandable controls, and recorded performance within agreed budgets.

### M6 — expand only after the slice works

Owners: Content, Economy, World; Integration validates each addition.

Convert remaining species, add contracts and regions, then expand upgrades and difficulty based on playtest evidence. Each addition needs recovery metadata, spawn feasibility, transport clearance, encounter counterplay, and performance validation.

Defer procedural maps, multiple trucks, extensive crafting, weather simulation, body decomposition, roster-wide ragdoll conversion, and deformable rope simulation until justified by the core loop. One dinosaur ragdoll belongs in the early prototype.

## System boundaries and shared contracts

Proposed names are design contracts, not existing classes.

| System | Owns | Must not own |
|---|---|---|
| RunDirector | Run phase, day/deadline, settlement transitions | Vehicle physics |
| HuntService | Contract eligibility and progress | Instant kill payouts |
| CarcassLifecycle | Stable body identity and life/transport/delivery state | Quota presentation |
| Vehicle/Winch | Driving, hook, pull, secure/release | Money or quota changes |
| DeliveryService | Eligibility, exactly-once acceptance and receipt | Client-trusted reward claims |
| Economy/Quota | Cash, credited value, prices, success/failure | Scene trigger implementation |
| SaveService | Versioned durable records and recovery | Uncontrolled serialization of live scene objects |
| InteractionResolver | One focused action and blocked-action explanation | Per-object competing key listeners |

Use data assets for species, hunts, quota curves, truck/cargo profiles, and upgrades. Runtime records use stable IDs. Lead owns shared API/schema revisions. Delivery and persistence must have a tested transaction boundary so interrupted saves cannot duplicate payment or delete unpaid cargo.

## Decisions to settle before dependent implementation

| Decision | Recommended starting point | Needed by |
|---|---|---|
| Solo or co-op; crew size | CONFIRMED: online 1–4 players, solo supported | M1 architecture |
| Truck capacity and body handling | CONFIRMED: several small OR one large; handling/capacity values need tuning | M1 |
| Contract spawning | Feasible existing targets or controlled spawns; avoid impossible hunts | M2 |
| Deadline progression | CONFIRMED: running timer with early return; outside-base players die and haul is lost at expiry | M3 |
| Failed quota/death losses | CONFIRMED: crew wipe loses haul/day; missed final quota ends run, restarting with starter equipment | M3 |
| Campaign persistence | Checkpoint saves before arbitrary mid-expedition saving | M5 |
| Roadmap pressure systems | Add one at a time after playtesting | M6 |

## Overlooked cases to cover

- Truck overturned, submerged, stuck against trees, blocked at base, or abandoned far away.
- Carcass killed on a cliff, underwater, outside the map, beneath terrain, or beyond reachable roads.
- Hook attached twice, player switches seats while holding it, cable blocks, load detaches at speed.
- Dinosaur death animation/navmesh/collider transition conflicts with cargo physics.
- Very large body only partly crosses the delivery bay; choose a clear acceptance anchor/volume rule.
- Day ends or a player dies during winching/delivery; saved receipts and physical bodies disagree.
- Predators attack while loading. Carcass attraction is optional later, with explicit AI/performance work.
- Camera motion, shake, tiny prompts, color-only tension indicators, and hold inputs exclude players.
- Truck geometry, bridge width, turning radius, slopes, and base doors do not fit the supported haul.

## Validation and task discipline

Use small logic tests for quota boundaries, reward idempotency, contract state, and save migration. Use Play Mode/packaged-build scenarios for vehicle, cargo, scene wiring, interactions, and co-op. Do not substitute a code review for a driving playtest.

Track each task as: ID, milestone, owner, status, dependencies, allowed files/assets, acceptance evidence, reviewer, and unresolved risks. Statuses: proposed, ready, active, blocked, review, done, deferred. Do not mark done without appropriate evidence; record unavailable checks honestly.

Immediate ready work after this plan: resolve baseline scene/build state, settle solo/co-op scope, then implement M1's isolated recovery proof. There are no time estimates yet; vehicle prototype findings determine credible estimates.
