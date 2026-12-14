# M2 delivery receipt review

Reviewed 2026-12-14 against workspace source and closed captures. The guest operator sees a temporary specimen count and updated running totals. The success line does not show how much this launch earned or whether the contract paid.

## Guest switch captures at 960×540

Visually inspected all four guest PNGs in each closed run at native size. Across both runs, all eight PNGs and four peer JSON files matched their manifest hashes. Frame numbers below are from the guest phase records.

| Guest PNG | Contract · delivery-pair-a46fe5601b9146b78adf76be7c0707a2 | Base · delivery-pair-d5d13dfb4c994aaca89a791e376cbbde |
| --- | --- | --- |
| `guest.before.png` | 567 · $100 cash, $0 / $500 quota | 610 · $100 cash, $0 / $500 quota |
| `guest.success.png` | 576 · $212 cash, $112 / $500 quota | 620 · $190 cash, $90 / $500 quota |
| `guest.cleared.png` | 1433 · $212 cash, $112 / $500 quota | 1521 · $190 cash, $90 / $500 quota |
| `guest.empty1.png` | 1439 · $212 cash, $112 / $500 quota | 1529 · $190 cash, $90 / $500 quota |

- **Before.** Both guests aim at the red switch. The Raptor is visible on the right of the pad, the truck is to the left and “E  Launch cargo” is visible without a result line.
- **Success.** The body disappears in both views. “Launched 1 specimens” appears above “Launch in progress” and replaces neither the hazard nor the totals. The singular count needs “specimen”. Both runs show identical result text despite the $22 difference. The contract record confirms a $90 base plus a whole-dollar $22 bonus at 25%. The guest must compare earlier totals to infer the payout.
- **Cleared.** At approximately 4.05 seconds after the launch stamp on each guest clock, the result and busy text are gone. “E  Launch cargo” returns on the empty pad.
- **Empty retry.** “Place a loose carcass or fallen crewmate on the pad” fits above the available action. Neither guest shows a second increase. Host records independently show one receipt at success, an empty host personal notice and a rejected duplicate in each run. There are no host screenshots in this set.

**Legibility passed in all eight frames.** The coral “Cargo launch kills everyone on the pad. Check it first.” warning stays readable at y377. The result at y407 and action at y465 have separate dark backgrounds. No clipped text, gear obscuring glyphs or overlap with the side meters. Both success records have a guest clock just behind the positive server stamp (about 19 ms and 9 ms respectively). The busy state is already visible. These stills do not establish animation timing.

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
- **Still unverified in rendered paired play.** Host view and reversed operator roles, simultaneous retry, rescue-only and mixed launches, delayed rejection across teammate success and lock expiry, and final-day payment through return, shop and reconnect. No reviewed frame shows an itemized payout, delivery history or successful quota rollover.
