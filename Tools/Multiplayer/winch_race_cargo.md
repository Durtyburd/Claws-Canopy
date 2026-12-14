# M1 carcass authority review

**Observed risk.** A dynamic secured large tow can remain claimed and consume the entire truck capacity after its root falls far below the truck. No general carcass world boundary or loss transition was found in the reviewed runtime paths. The player Y < −15 expiry check in `PrototypePlayer.FixedUpdate` applies to the player. The coordinates below are synthetic probes, with no proposed gameplay boundary.

## Existing handling

| State | Server decision | Consequence |
| --- | --- | --- |
| Hand | `PrototypePlayer.Drag.UpdateDragging` checks claim, body and a 5.5 m COM leash. Jumping omits Y. Input freshness is under 0.3 s. | The vertical probe retained grip during jump and released afterwards. A removed object clears the grip ID. A delayed tap drop for a different ID left the replacement alone. A held drag can seek again after removal. StopDragging releases only its own unsecured claim. |
| Hook | `PrototypeWinch.FixedUpdate` releases beyond 1.15 × cable range, 34.5 m with the forest scene's 30 m setting. | With the winch at the origin, −20 m Y retained the hook, −40 m released it. Neither a queued secure nor unhook changed the replacement hook or bed load. |
| Small secured | Kinematic body gets MovePosition and MoveRotation requests every fixed update using bed slot and COM. | After displacement to (600, −40, 0), the test observed a bed move request with ownership intact. No actual movement was simulated. |
| Large secured | Truck pulls the dynamic tow with slack. `PrototypeCarcass.PullTowards` discards vertical offset for towing. No hook-length release runs on secured cargo. | At (600, −40, 0) a pull was requested and capacity remained full. Manual unload freed capacity without a small-load relocation. Removal followed by pruning freed it too. Neither path paid. |

Hand-to-winch transfer uses the server's claim ID. Body use validates expected ID and grip mode. Secure, unhook and unload require observed truck, intent and revision. Server checks alive, seat, cooldown and range, then prunes before comparing revision and validating claim. Pruning a removed top load invalidated the pending unload and spared the next body. A fresh unload succeeded. Personal release still cancels the sender's hand before truck validation. Held Reel is a fresh-input level on the truck, so it can pull a replacement. The existing schedules observed one replacement pull at 0.28 s, zero at 0.30 s and one with renewed input at 0.31 s. No general hand claim generation or lifetime token was found.

`PrototypeSessionManager.ClearExpeditionCargo` destroys tracked targets and remaining active undelivered networked carcasses at departure, expiry, wipe and before deployment. `PrototypeTruck.ResetAtBase` resets the vehicle. Winch pruning removes null or delivered cargo, clears cached rotation and republishes count and large-tow state. `ForgetDelivered` has no production caller found. Losing an object from Mirror's registry alone is a separate timing case. Dynamic `NetworkServer.Destroy` removes the spawn before scheduling Unity destruction. Pruning tests Unity null or delivered state. The harness models the completed destruction boundary only. Same-frame dispatch during that interval remains unverified.

## Credit path

`PrototypeDeliveryBay.Launch` checks active server hunt, cooldown and truck clearance. Its cargo loop requires a loose unsecured root within ±5 m X/Z and −0.5 ≤ relative Y < 5. `PrototypeCarcass.TryDeliver` relies on that caller for location and attachment eligibility, checks authority and death, and commits removal only after `PrototypeRun.TryDeliver` accepts the receipt. The run checks authority, active hunt, settlement and value. `QuotaLedger.TryRecordDelivery` rejects duplicate receipts and overflow before increasing cash and quota credit. Avoid calling the lower-level receipt methods as a substitute for pad eligibility.

With a synthetic 80-unit body and no contract, both balances stayed at 100 cash and 0 credit across loss, removal, stale operations, outside-pad, settlement and non-authoritative body probes. After fresh unload and explicit placement at relative Y −0.5, balances became 180 and 80 with one receipt. A second loose body carrying the same receipt remained undelivered and balances stayed unchanged. Existing editor coverage includes `PrototypeQuotaTests`, `LoadedRecoveryValidation` and `RecoveryPlayValidation` for duplicate receipts. Those editor tests were inspected only.

## Repeat offline

Run each command in a fresh PowerShell 7 session from the project root. The harness uses in-memory C# types.

```powershell
& ./Tools/Multiplayer/winch_race_test.ps1
& ./Tools/Multiplayer/winch_race_test.ps1 -Revision -Cargo
```

Observed 30 baseline schedules, 16 revision controls and 8 cargo scenarios passing. Cargo mode reuses the existing extracted command and winch harness, adds the actual pad predicate and eligibility expression, carcass and run delivery methods, publication and full ledger. Doubles supply actors, transforms, sight, timing, object removal, value, contract and active run. The test omits the full launch sequence, Mirror delivery, real physics, saves and rendering. Retention checks characterize current behavior and should be revisited if a loss rule is approved.

## Missing decisions

- Which world volume, reference point and persistence time qualify as loss, especially during jumps, river crossings and transport?
- Should a lost body remain recoverable, return to a valid pose or be retired? What happens to its existing identity, contract eligibility and any pending operation during that transition?
- Should a new loss transition immediately detach and invalidate pending hand and Reel input, and how should clients learn why capacity changed?

No new recovery, credit or input policy was implemented.
