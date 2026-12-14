# M2 delivery receipt review

Reviewed 2026-12-14 against workspace source and existing CrewPreview evidence. No game run. The M2 receipt in `REVAMP_PLAN.md` is only partially visible. The operator gets a temporary count. Both peers see running totals. Neither sees the money or quota earned by this particular launch.

## What the current code shows

| Situation | Visible result and limitation |
| --- | --- |
| Host or guest activates the switch | The server stores the return string on that player for four network seconds. Only the local player's HUD draws it at y542. For one specimen the actual string is “Launched 1 specimens”. The other peer can see the animated pad, shared totals and, when aiming at the switch in range, “Launch in progress”. None identifies the payout. |
| Both use the switch together | At a positive network time the first accepted request starts the four-second lock. The second gets “Launch in progress” once. The winner can see both the count and the aimed busy hint. A subsequent valid retry inside the lock replaces even the winner's count with busy. The 0.12 s personal action cooldown can silently discard an earlier retry. No second payout follows from a busy response. |
| Rescue only | “Crew revived at pod (1)” for the operator. Same animation and lock, zero cash or credit earned. A released downed crewmate returns at 1 HP with their own notice cleared. A carried body is excluded. |
| Mixed launch | “Launched 1 specimens. Crew revived at pod (1)” for one of each. Only accepted specimens pay. Living occupants die after rescue selection and cannot be revived by that launch. A downed operator sees the downed HUD instead of the receipt. |
| Earlier personal rejection, then teammate succeeds | A replicated positive lock suppresses cached truck and empty-pad rejections. Before the stamp arrives they can still show. At exactly four seconds a retained rejection is displayable again. The client has no rejection timestamp or launch ID to distinguish a delayed stale value from a fresh failure. This is a possible ordering gap, not an observed network failure. |
| Returning, waiting or rejoining | The totals draw before the returning, downed and spectator gates. Those gates and seated prompts bypass y542. Field menu and F5 replace the field HUD. Reset clears the notice. A late joiner gets current state without a previous operator's result. No receipt history is displayed. |

Sources under `Assets/Scripts/Prototype` include `PrototypePlayer.cs` (CmdAction, UseStation, FixedUpdate, PrepareForNight, OnGUI), `PrototypePlayer.Hud.cs` (DrawFieldHud, DrawFieldPrompts), `PrototypePlayer.Rescue.cs` (ReviveAtPod), and `PrototypeDeliveryBay.cs` (Launch, Update).

## Cash and settlement

- `PrototypeCarcass.TryDeliver` and `Economy/PrototypeRun.TryDeliver` commit each accepted cargo ID once through `QuotaLedger.TryRecordDelivery`. Cash and credit rise equally, including the eligible integer contract bonus. The first paid match closes the contract. Spending reduces cash only. The field menu can show “BONUS PAID” and the percentage. It does not show the amount. Ledger receipt IDs prevent replay and do not describe a displayed transaction.
- Meeting quota early leaves the hunt active. At settlement `QuotaLedger.AdvanceDay` retains balances on intermediate days. Final success keeps cash, advances the cycle, resets day to 1 and credit to zero, and raises the target by the configured increase. The HUD shows night and totals without a cycle-completion receipt. A launch just before settlement can lose its visible count and intermediate credit before the guest sees either. Subtracting successive HUD balances cannot reliably reconstruct payment.
- Final failure retains the failed totals during return, then `PrototypeSessionManager.ResetCrewAfterSettlement` restarts the ledger before resetting actors. The wipe path waits three scaled seconds, other paths yield one frame. `ReturningToShip` replaces field feedback with return or quota failure text. A saved shop is separate from a launch acknowledgment.

## Per-launch accounting regression

Run `pwsh -NoProfile -File Tools/Build/CheckDeliveryReceipts.ps1` from the repository. The existing pad interlock double uses a fixed value of 10, and the multiplayer cargo double disables contract matching. This check isolates the missing combination of variable values, an active offer, and rescue results. It extracts the production bay launch and pad predicate, carcass value and delivery, contract matching and closure, run delivery and publication, and uses the entire production quota ledger. Scene queries, bodies, revival and transport are deterministic doubles.

Both orders passed all six attempts below with a synthetic 25% offer. Each attempt compares the returned count or rejection, revived bodies, exact new ledger IDs, removed roots, launch stamp, offer state and changes to both ledger and published balances.

| Network time | Attempt | Added cash and quota credit each |
| --- | --- | --- |
| 10 | One nonmatching body, offer remains open | $40 |
| 14 | Matching duplicate ID rejected, one revival, one carried body excluded | $0 |
| 17.99 | Busy with mixed cargo and two downed crew | $0 |
| 18 | Same duplicate rejected, three fresh specimens and two revivals | $263 or $273 |
| 18.2 | Immediate busy retry with fresh matching cargo | $0 |
| 22 | Next matching specimen after offer closed | $80 |

The mixed base is $40 + $83 + $120. With $83 processed first among accepted matches, integer bonus is $20. Reversing those matches makes it $30. Both return the identical “Launched 3 specimens. Crew revived at pod (2)” message. The bay requests unsorted objects. These synthetic values demonstrate why the count alone cannot establish the actual payout. They do not establish which order occurs in a scene or prescribe a different bonus rule.

Five one-off in-memory negative controls were rejected individually. They removed the bonus, allowed duplicate payment, shortened the lock to three seconds, added one extra quota unit, or inflated the mixed count. No production files changed. This suite observes synchronous server-side deltas only. It cannot confirm network timing or what a player sees.

## Evidence and outstanding checks

- Reran `CheckPodHints.ps1` (66 checks) and `CheckRescueHud.ps1` (both groups passed). These exercise extracted HUD logic with mocked state, including success, busy suppression, the four-second boundary, crew states and return priority. They do not render the switch or deliver packets.
- Inspected `Tools/Controls/PadInterlockChecks.cs` for both request orders, mixed rescue, held bodies, delay and stale results, and `Assets/Tests/Editor/PrototypeQuotaTests.cs` for duplicate credits and rollover. These are source assertions, not new runs. `Tools/Multiplayer/winch_race_cargo.md` records a synthetic $80 delivery from $100/$0 to $180/$80 with duplicate rejection.
- `Docs/PROJECT_TRACKER.md` records paired rescue runs including `rescue-pair-47fgo82w`. The host calls the bay directly in `RescuePairCheck.cs`. The $100 to $60 change was a later health purchase. No switch notice was tested. `Builds/CrewPreview/CargoHudChecks/result.txt` covers prelaunch hazards only. The reviewed `EnvironmentChecks/environment-launch.png` shows the pad with HUD hidden. The reviewed `SaveChecks/2026-12-14_10-01-19-722_UTC_return-day3-quota-failed.png` shows night 03, $60 cash, $0/$500 and quota failure during return. It does not show successful rollover.
- **Still unverified in rendered paired play.** Capture both screens before and after real switch use in both operator orders, simultaneous retry, rescue-only and mixed launches. Compare count, accepted value including bonus, both balances and duplicate rejection against server records. Delay a rejection across teammate success and lock expiry. Settle immediately after final-day payment, then check both peers during return, in the shop and after reconnect. No reviewed frame proves a visible per-launch reward, delivery history or successful quota rollover.
