# Competing recovery inputs

Run `pwsh -NoProfile -File Tools/Multiplayer/winch_race_test.ps1` from Claws-Canopy. The 30 schedules extract production press capture and server delivery separately. They require stale requests to leave the replacement untouched and fresh requests to remain usable. Held Reel and hand acquisition retain their prior behavior.

## Production revision controls

Run `pwsh -NoProfile -File Tools/Multiplayer/winch_race_test.ps1 -Revision` for 16 additional schedules covering the production guard, unresolved guest targets, cleanup, shared cooldown, personal release, ownership and fresh retries. Both modes use the complete production winch without injecting a test counter.

The winch advances a checked 64-bit counter at server start, hook assignment, nonempty clear and changes in published cargo count. The current list mutates through append, pop, explicit removal and pruning. Each distinct mutation is published before the next command. Secure can advance twice. Compare for equality, never for an exact increment. A future direct same-count list replacement would need its own advance. Do not derive a revision from the final replicated count or hook ID.

The stale requests failed while an updated teammate request could still succeed. The same-ID control submits otherwise identical old and current requests directly to the winch at the same instant to exclude cooldown masking. Pruning, cable loss, changed nearest truck, restart, unresolved hook, incorrect mode and foreign ownership were tested separately. The harness splits the player command at its declaration to schedule delivery of the original primitive values. It does not prove transport serialization, timing or the behavior of a shipped fix.

## Historical behavior before revision gating

| Serialized server order | Outcome |
| --- | --- |
| A hooked. P starts holding Use over B at 0, Q queues Secure or Release at .40, P releases A at .44 and finishes the B hold at .46, Q dispatches at .48. | The pending action secures or releases B. The 80 ms delay is synthetic. No reordering within a player's reliable stream is required. |
| Unhook A and re-hook the very same A before dispatch. | Old secure and release both affect the new attachment. Checking only target netId would still accept this. |
| P and Q release the same hook with one load already in the bed. | First unhooks, second unloads the bed. With two secured loads and no hook, two presses pop two slots. |
| P secures before Q's hook release. Reverse those two. | In the first order Q unloads the newly secured body. In reverse order the secure sees no target and does nothing. |
| P replaces secured A with secured B before Q's unload. | Count stays one at both observations. Q unloads B. If B is only hooked, Q releases the hook instead. |
| P changes nearest winch before dispatch. | Secure affects the new nearest truck. Synthetic two-truck control. The reviewed scenes each have one winch. |
| Two hooks or hand and hook contest one available claim. | First valid claim wins. Changing aim before the 0.45 s Use threshold cannot retarget the pinned press. A teammate cannot secure an unrelated hand-only body. |
| Reel last received at 0, original hook released and replaced. | No pull until another player refresh tick. Still-held input refreshed the replacement at .28 s. At .30 s the old input was stale. Renewed input at .31 s pulled the replacement. These are pull calls, not measured displacement. |
| Release with a hand claim and a different shared hook. | Both are released by the same action. Whether this is desired is a separate design decision. |

The optional hand claim path now uses the real `TryTransferClaim`. A moving truck or unavailable capacity leaves the hand claim intact. The moving case retains both latched tap and momentary drag modes with hand reacquisition deliberately obstructed. Successful transfer survives a subsequent drag release. Wrong, zero, same, stale and already-secured owner transitions are rejected. Ordinary free-body attachment still uses TryClaim. No overlapping claim appeared in these controls.

## Current dispatch

The player sends the observed truck ID, operation and revision through CmdWinchAction. CmdAction rejects legacy actions 1 and 2. After actor and cooldown checks, release cancels personal grip independently. Server selection must still resolve the same nearest truck within 5 m. TryOperate prunes dead entries before comparing revision and checks claim and operation before invoking the existing winch methods. A missing observer target prevents a truck operation. A destroyed target ID clears on the next authoritative tick. The server still allows teammates with fresh state to operate the winch.

## Scope

The PowerShell driver reads the complete PrototypeWinch, the actual cargo claim methods and relevant player input, cooldown, nearest winch, action, body-use, drag and reel branches into an in-memory harness. The player action excerpt excludes unrelated actions. The simulated operators are alive, standing and in range unless specified. Command delivery is scheduled directly. Aim, visibility, collision paths, cargo position, clock, authority and spawn registry use doubles. No Mirror transport, real input, solver timing, session lifecycle or rendered HUD was exercised. Timing examples demonstrate possible orderings and do not measure network latency or frequency.
