# M4 loaded driver disconnect coverage

**PASS for both parked-truck cases.** The host kept the same secured load after the guest driver disconnected, entered and exited the truck, then released that body once without payment. The guest and host reported different centers of mass. The ownership result does not establish pose agreement.

## Earlier loopback controls

I ran each existing verifier in read-only `--verify` mode against the closed folders in the user temporary directory. All nine reports passed. Prefixes below identify the reviewed runs. Their JSON manifests reported zero exit codes on both peers. These are separate sessions.

| Fixture and run prefixes | What the evidence covers | Remaining gap |
| --- | --- | --- |
| DriverPairCheck · `da771f63`, `ef82f2f2` | Host 3, guest 4, truck 1. Actual guest entry, two blocked exits, owner-only notices, walking, second entry, steering with brake and seated StopClient. Host retained the camera and released the controls despite the obstruction. | No load staged or verified. The host does not attempt entry, winch operation or cargo inspection after departure. Truck kinematic throughout. |
| CapacityPairCheck · `289f3b56`, `42b39b7c` | Ten phases each. Guest joins with a small load secured. Both peers check truck claim, secured body identities, small-to-large and reverse same-count swaps, hook priority, capacity and emptying. | Host directly attaches, secures and releases. Scaled time paused. No driver departure. |
| CapacityPairCheck motion · `8b09e71d`, `a69902a3`, `dd12f67b` | Fifteen phases each. Replicated motion gate under staged speed and reflected FixedUpdate. | No sustained driving, physical tow or disconnect with cargo. |
| CapacityPairCheck revision · `5d2f4f26` | Twenty-two phases including six guest commands. Stale and fresh detach, secure and unload on changed hook or bed state. | Paused host with fixture cooldown resets. Guest remains connected during the probes. |
| SameHostRejoinCheck · `5d677d2e` | Host 3 continues. Guest IDs 4, 20 and 21 across two departures. Observer cleanup, rejection of waiting movement and next-deployment handoff. | No truck or cargo assertions. |

The capacity fixture finishes its normal sequence empty. Its checks at join do not establish that a load survived another player's removal. RescuePairCheck's Reel probe starts with an empty winch. PodPairCheck disconnect concerns a pod seat. The single-host UnloadCheck and RexBridgeHaulCheck use `NetworkServer.listen=false`.

**Relevant offline coverage.** `Tools/Controls/test_disconnect_grip.py` includes `driver-bed` and `driver-tow`. In `DisconnectGripChecks.cs` a guest transfers a hand claim to the winch and secures it. The harness assigns the driver fields, calls OnStopServer directly, checks parked controls and spectator exclusion, verifies the truck retains the same receipt ID, ticks the bed or tow and dispatches a host release. It models the claim decision well. It cannot establish real Mirror destruction order, authority lists, seat ray, articulated motion, collision restoration or usable replicated objects. This review inspected that harness without rerunning it.

## Ownership and teardown trace

1. **Separate identities.** PrototypeSessionManager spawns hunt targets on the server without assigning guest authority. PrototypePlayer.CmdAction(0) sets the server truck reference, replicated truck ID and SetDriven(true). It does not transfer the truck to the guest connection. PrototypeWinch.ClaimId uses its net ID in a live session. The body tracks that gameplay claim separately from Mirror connection ownership. Preserve both body net ID and CargoId across the handoff.
2. **Normal guest departure.** PrototypeSessionManager.OnServerDisconnect delegates to Mirror NetworkManager, then NetworkServer.DestroyPlayerForConnection and connection.DestroyOwnedObjects. The departing player runs OnStopServer, clears crew carry, cancels personal drag, calls LeaveTruck(true) and leaves the roster. StopDragging only releases the player's own unsecured claim. Forced exit bypasses the standing-room denial. PrototypeTruck.SetDriven(false) zeroes throttle, steer and wheel and sets brake. None of these operations pops the winch bed. With a living host and no settlement, no expedition cleanup is expected.
3. **Continued truck use.** Winch FixedUpdate prunes delivered or destroyed bodies and maintains the small kinematic bed slot or pulls the dynamic large tow. A seat change alone does not advance OperationRevision. A living crew member can enter an undriven truck using the actual interaction ray. For unloading, RequestWinchAction(false) captures the observed truck, intent and revision. CmdWinchAction checks life, pod chair, cooldown and nearest truck strictly within 5 m. TryOperate prunes, compares revision, requires no hook and validates the top truck claim. Release clears the claim, restores truck collision pairs, updates capacity and advances the revision. The small rig relocates beside the truck. The large rig releases in place. No delivery credit is due. The server's physics modes differ from the guest's kinematic proxies.
4. **Which guest can act.** Another already-deployed living guest could use the same server path. A reconnect during the hunt gets a new waiting identity with IsAlive false. That identity cannot immediately reclaim the vehicle. A new deployment clears expedition cargo, so it cannot prove takeover of this same load. A true surviving remote operator would require a third peer present before deployment.
5. **Other termination paths.** A wipe, departure, expiry or new deployment calls ClearExpeditionCargo, which destroys hunt targets and outstanding active network cargo. The destroyed-object reference may not compare null until Unity finishes destruction. Observe a subsequent fixed step before judging pruning. Truck ResetAtBase handles vehicle state. Winch OnDestroy releases surviving claims and restores truck collisions when simulation is allowed. A scene truck can survive session shutdown, so its destruction is not a reliable guest-disconnect signal. Full host stop goes through Mirror server shutdown and spawned-object cleanup. Winch OnStartServer advances revision and prunes stale entries. Same-process host restart with a loaded truck remains a separate unverified lifecycle case.

## What the two loaded runs establish

Both players deployed into day 1 before the server staged an upright kinematic truck and elevated deck at Y 150. After the original exit and walk, the host spawned a fresh animal, applied lethal damage, positioned the dead rig for pickup, attached it through TryAttach and secured it through TrySecure. The guest then reentered. The second blocked exit, marked steering and normal StopClient occurred with that load aboard. This isolates seated driver loss from the guest's ability to acquire cargo.

| Closed evidence | Small bed | Large tow |
| --- | --- | --- |
| Folder suffix | `a3b9e757d2f44359bfcf94938fc360e8` | `35e40f680823497d89f81a7ee6806b07` |
| Species and CargoId | Raptor · `8b8e8bbdaaad45b6905199aa2e2cdb3e` | TRex · `3d52b2e68e76434283e42240682050c8` |
| Host / guest process IDs | 20040 / 30284 | 51080 / 48232 |
| Guest loopback port | 56827 | 49267 |
| Marked forward / neutral / steering messages received by host | 112 / 1 / 6 | 96 / 1 / 5 |
| Secured host rig | 15 kinematic bodies, maximum bed COM gap 0.000000596 m | 15 dynamic bodies, staged laterally |
| Capacity while secured | Small available, large unavailable | Both unavailable |
| Host frames at removal / takeover / supported exit | 3767 / 3773 / 3806 | 3318 / 3327 / 3366 |
| Host frames at release / final check | 3852 / 3917 | 3413 / 3481 |

Each run used host player 3, guest player 4, truck and winch 1, and cargo body 20. These IDs are session-local. The two receipts distinguish the bodies across sessions. The server socket was 127.0.0.1:17985. The two processes in each session reported separate empty pinned save scopes.

- **Before departure.** Four paired phases covered loaded, cab2, denied2 and steering. Both peers reported the same receipt, one secured truck claim, no hook and revision 4. Guest driver 4 occupied vehicle 1. Across the entire route only the guest recorded the two blocked exit RPCs. Every driver sample had one active listener per process.
- **Through departure.** The host retained the original body and truck claim after guest removal, while taking the driver seat as player 3 and after successfully exiting. The original guest camera and listener were gone, with zero final guest listeners and one retained host listener. The host reported neutral throttle, steering and wheel with brake applied after departure. The guest remained offline during takeover and unload.
- **Release.** After normal cooldown the host issued one RequestWinchAction(false). The original body's attached, claimed and secured flags cleared. The only observed revision change was 4 to 5. All 90 tested host truck/load collider pairs went from ignored to enabled for collision. Both sizes fit, count was zero, and the loose rig was dynamic. These observations held through the final check after ten fixed waits. All cargo rows showed delivered false, cash 100 and quota credit 0. The check covers one successful requested release and its resulting state. It has no separate delivery ledger dump.

## Position discrepancy and scope

The reports contain Rigidbody.worldCenterOfMass on each peer. Comparing corresponding phases gives the following Euclidean distances in metres.

| Species | loaded | cab2 | denied2 | steering |
| --- | ---: | ---: | ---: | ---: |
| Raptor | 0.9555 | 0.9555 | 0.9555 | 0.9555 |
| TRex | 3.3607 | 3.3594 | 3.3927 | 3.3982 |

For the stationary bed load the host center stayed at approximately (−0.650, 151.100, −1.250) and the guest center at (0.260, 151.380, −1.170). Only the host evaluates the bed slot gap. Zero guest bedGap and collider-pair counts are unused fields. The guest proxies are kinematic. The two clocks and render frames are independent, and the large rig moved between samples. These records lack matched source times, local centers of mass, root rotations, skinned vertices and corresponding collider transforms. The discrepancy warrants a separate pose comparison. Its cause and visible effect remain unresolved.

The parked truck proves retention, control transfer and release under the staged conditions. Moving tow performance, obstruction-safe unload, impact impulses, post-release observation by another remote player, abrupt transport loss, full host restart, save restoration and Steam routing remain outside the test. The guest cannot observe changes after its own disconnect.

## Independent recheck

Both arm-specific offline verifiers passed. A separate PowerShell read checked 48 SHA-256 entries and 44 exact token files per folder, and reconciled the ownership, identity, capacity, revision and balance fields across nine host and four guest cargo rows per arm. All four exit codes were zero. The manifests do not authenticate the executable. All four Unity 6000.3.11f1 logs reported a D3D12 info queue query failure and the development PlayerConnection discovery broadcast separately from loopback gameplay. No exception or assertion failure was found.

From the project root, these commands only read the closed evidence.

```powershell
python -B Tools/Multiplayer/driver_pair.py --verify "$env:TEMP/driver-pair-a3b9e757d2f44359bfcf94938fc360e8" --cargo small
python -B Tools/Multiplayer/driver_pair.py --verify "$env:TEMP/driver-pair-35e40f680823497d89f81a7ee6806b07" --cargo large
```
