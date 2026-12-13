# Recovery prototype setup

On foot, PrototypePlayer.Drag uses the same exclusive PrototypeCarcass claim as the truck. The host checks visibility and reach, limits walking speed and applies bounded force across the active rigidbodies. The grip ends on release, stale input, separation, death, vehicle entry, disconnect or reset. Large cargo is slower. A blockage can stop the body while the player continues, so keep turns shallow. Check the western foot entrance with a small carcass before changing its clearance.

`PrototypeTruck` and `PrototypeWinch` belong on the same truck root, alongside a Rigidbody and NetworkIdentity. Give the truck collision geometry that leaves the intended underbody clearance. Configure seat, safe exit, and rear cable anchors. In multiplayer add server-to-client transform synchronization to the truck and every carcass; remote clients do not simulate the truck.

Only the owning player's validated server requests should call the public APIs. The winch verifies proximity, cable range, occupancy, stopped-truck conditions, and obstructed hook/pull paths as a second layer. A body must expose the shared PrototypeCarcass claim/delivery state. Release claims before reusing a carcass after a reset.

Flow: `TryAttach(body, actor)` -> repeatedly `Reel(true)` -> `TrySecure()` -> transport -> delivery. `Release()` releases the current hook, or unloads the last secured cargo when there is no active hook. Call `ForgetDelivered(body)` on acceptance for immediate cleanup; FixedUpdate also removes delivered/destroyed cargo.

Capacity is three small bodies OR one large body. Small bodies are kinematic on the bed without transform parenting. A large body remains dynamic and follows a bounded acceleration target behind the truck. This is a recovery proof, not finished suspension, articulated rope, or full ragdoll towing. The current winch line shows the active hook; secure-tow cable presentation can be expanded with the art pass.

Truck input expires after half a second without updates. Reeling also requires refresh and stops when the truck is moving. Battery currently meters throttle use only; separate headlights/work-light loads and field charging recovery rules remain future work. Truck damage disables power at zero health but does not implement exposed-seat extraction or repair pricing.

Required play checks: small load / three-load / large-load route, simultaneous hook attempts, blocked pulls, server/client ownership, release/unload, delivery while attached, driver disconnect/input expiry, depleted power, slopes, collision/reset and load-destruction cleanup. These checks require the integrated scene; source inspection alone does not pass them.
