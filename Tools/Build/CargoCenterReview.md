# M4 cargo center and guest recovery prompts

## Recorded state

The parked truck runs in [driver_cargo_review.md](../Multiplayer/driver_cargo_review.md) have **no demonstrated prompt disagreement**. In both peers' `loads[phase=loaded]` rows, body 20 is attached and secured, count 1, hook false. `PrototypePlayer.Hud.BodyHint` excludes secured bodies before reading the center. With no active hook, `RecoveryHint` uses the replicated count and operator-to-truck distance. Unload and personal release do not test cargo center. The driver fixture attaches and secures directly on the host before the recorded phases. The guest disconnects before unload.

I read the host and guest JSON in the two referenced temporary folders. The truck is stationary. The large tow remains dynamic. The two peer samples lack a common physics timestamp and do not prove the guest center equals its root. The following calculations freeze each pair of reported centers and model that hypothesis. They do not measure rendered displacement.

| Run | Host world center (m) | Guest world center (m) | Separation |
| --- | --- | --- | ---: |
| a3b9e757 Raptor | (−0.650, 151.100, −1.250) | (0.260, 151.380, −1.170) | 0.955 m |
| 35e40f68 TRex | (−0.018, 151.387, −5.120) | (1.697, 149.440, −7.256) | 3.361 m |

## Which decisions can flip

Distances below are Euclidean, in host / guest order. For aimed comparisons assume a loose, claimable dead body, the same visible limb in reach, free capacity, a stopped truck and no earlier UI priority. Every row isolates the stated predicate. A first hit or clear path is not established by the numbers.

| Body and reference point | Distance (m) | Consequence if that branch is reached |
| --- | --- | --- |
| Raptor, recorded park feet (−3.4, 150.08, 1) | 3.697 / 4.449 | Guest says “Within 4 m to hook” although server center reach passes. Both pass grip distance. |
| Raptor, synthetic feet (5.2, 150.08, −1) | 5.944 / 5.111 | Guest can offer grip if a limb and eye path qualify. Server fails the 5.5 m acquisition test. |
| TRex, recorded park feet | 7.114 / 9.724 | Both beyond 5.5 m. No threshold flip here. |
| TRex, synthetic feet (−2.8, 150.08, −4) | 3.272 / 5.589 | Guest returns “Move closer to the center of the body” before either path test. Server passes both distance gates. |
| TRex, synthetic feet (4, 150.08, −8) | 5.113 / 2.503 | Guest passes 4 m center reach while host rejects hook. Both pass grip distance. |
| Raptor, winch | 1.990 / 1.969 | Both inside 3.5 m secure range and 30 m cable range. |
| TRex, winch | 2.002 / 4.842 | Both inside 30 m. With an active resolved hook and operator within 5 m, guest would suggest Reel or “Exit truck to reel” alongside possible server status “Ready to secure”. Host passes secure distance. |

Winch point (0, 151.30, −3.12) follows from `DriverPairCheck.Stage`, reported parked truck (0, 150, 0), identity rotation and `LoggingForestBlockout.unity` transform 1784338202. Scene tuning is 4 / 30 / 3.5 m. For any fixed reference the distance error cannot exceed the center separation. A 30 m cable decision could flip near that boundary, never at these loaded coordinates. Truck selection (<30 m) and operation (<5 m) use actor and truck roots, independently of cargo center.

## Sight lines and scope

- `PrototypePlayer.Drag.InteractionRay` and `CmdBodyUse` select the nearest non-self collider, with 4.5 m for grip and 4 m for hook. The pinned network ID, hit distance and server closest-point check do not use center of mass. Different collider poses could separately affect those checks. `HandleBodyUse` can send the request for a dead kinematic proxy even if the hint discourages it.
- `BodyHint` and `TryBeginDragging` test eye to center. `HookBlockReason` and `PrototypeWinch.TryAttach` call `HasClearHookPath` from feet + 1 m to center. Both ignore triggers and exclude self and cargo. Hook also excludes the truck. A shifted endpoint can change either ray independently. “Grip blocked” and “Hook path blocked” are therefore possible even with an identical aimed hit.
- The large guest endpoint is 0.560 m below y=150. On a **shared** solid horizontal surface at that elevation with feet at y=150.08, the low ray crosses the surface 65.9% along its segment and the standing eye ray 75.5% along. Both host endpoints and the small guest endpoint stay above it. The recorded deck exists **only on the host** (`DriverPairCheck` calls Stage only when Hosting). No guest floor obstruction can be inferred from that run.
- `PrototypeWinch.LateUpdate` ends a resolved hook cable at the local center. Server reel obstruction, 34.5 m break distance, active hand leash and pull obstruction remain server decisions. The HUD reads server status for those. Delivery pad inclusion uses the transform root.

The smallest discriminating follow-up is a matched-time loose and then hooked sample on shared geometry. Record both root and local/world centers, the same limb hit and distance, eye and low-ray blockers, winch gap, visible hint and server result. Keep secured unload as a negative control. The existing records do not justify changing range constants.
