# Return road guest drive

Run from the repository root with an approved graphical Windows development preview. Reserve IPv4 loopback port 17985. The guest opens last and must have focus. The launcher never takes focus. Each invocation creates two slotless players with distinct pinned temporary save roots and separate role logs in one new evidence folder. No command alters an existing report.

```powershell
python -B Tools/Multiplayer/road_drive_pair.py --build Builds/CrewPreview
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-f95e571df0b74a56b426f086a9fe8552"
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-62bf42e3e9ee4bcb9c953701c03608a0"
python -B Tools/Multiplayer/road_drive_pair_test.py
```

The last three commands are offline. The launcher requires the dedicated `-cs-road-drive-pair` gate. The fixture uses existing CampaignLoopback, SaveCheck, PodPairCheck, RescuePairCheck, DriverPairCheck, GripCheck, DeliveryPairCheck and PlayerReturnCheck helpers. Only the host stages the load. Both players deploy normally before staging. The host pauses competing wildlife, resets the dynamic truck once at (20, .4656, 40) facing west, kills a spawned Raptor and uses TryAttach and TrySecure. The host places the guest beside the supported exit and observes from behind. Guest virtual input uses saved Use, Forward and Brake bindings through ordinary Update. The guest initiates braking from its own replicated X at or below 15. The host signals readiness for exit after a sustained fresh stop. Both peers acknowledge final samples before disconnect.

## Straight drive evidence and limits

Each JSON holds a setup and identity record, command packets, end-of-frame samples and, on the host only, fixed-step samples with positive tick numbers. The stable poses are start, cab, stop and foot. The guest has no authoritative controller grounding or truck simulation. Read speed, player input age and truck refresh age from host fixed rows only. Truck age is sampled after driver input refresh. Its value alone cannot establish pedal freshness. Compare input age and active packet order too. The verifier compares the payload sequence from the entry Use packet through the exit command. Idle packets outside those boundaries can differ.

For each settled pose, three samples must keep local bed error below 1 cm host and 5 cm guest and peer truck separation within 5 cm. Both must travel at least 5 m west, stay within 50 cm of Z 40 and stop before X 10. Throttle, explicit brake, at least 15 stopped ticks under .15 m/s and ten supported landing ticks are required. The local bed error uses RecoveryCenter and the truck's transformed bed slot. Motion comparisons interpolate the host render position at the guest playback network time between adjacent samples from cab through stop. Unbracketed samples stay unpaired. Neither moving offset measures contact, rendered skin clearance or one-way latency. The host mixes a physics center with an interpolated truck transform.

## Independently replayed straight trips

Both closed manifests passed. Each trip had guest 4 enter truck 1 once using E, hold W, brake with Space and voluntarily exit with Space held across E. The first chassis hit was 2.3071 m away on both peers in both trips. The active command sequence matched from the entry Use packet through exit. Each carried a different Raptor through the drive, supported exit and guest departure. The host retained the secured cargo at revision 4. Each balance stayed at $100 cash and zero quota credit.

| Measure | f95e571d | 62bf42e3 |
| --- | ---: | ---: |
| Raptor net ID / paused wildlife | 19 / 14 | 20 / 15 |
| Travel, host / guest (m) | 7.43475 / 7.43000 | 7.61745 / 7.62000 |
| Maximum lateral deviation, host / guest (mm) | 0.0801 / 0 | 0.0839 / 0 |
| Host peak speed (m/s) | 7.54526 | 7.62378 |
| Grounded ticks / sampled ticks | 200 / 200 | 204 / 204 |
| Powered ticks / supported exit ticks | 71 / 29 | 72 / 28 |
| Maximum settled bed error, host / guest (mm) | 0.0043 / 11.279 | 0.0038 / 12.740 |
| Maximum moving bed error, host / guest (mm) | 144.14 / 107.23 | 132.99 / 118.72 |
| Maximum settled truck separation (mm) | 6.473 | 5.082 |
| Maximum bracketed moving truck separation (mm) | 125.17 | 128.80 |
| Bracketed / unbracketed guest motion samples | 371 / 2 | 360 / 0 |

### Brake freshness and timing

Each owner sent 27 forward packets and 23 brake packets through exit. In 62bf42e3 both logs also show one brake packet after exit before neutral, for 24 total. Across active motion and stop the maximum host player input ages were 53.50 and 50.61 ms respectively. During the 57 and 58 driven braking ticks they peaked at 53.49 and 48.40 ms. Both traces ended braking with 35 ticks below 0.15 m/s. Player brake and truck brake were set with zero input and throttle, well inside the player's 300 ms freshness window. The truck refresh age read zero after the same-step update in each trial, inside its separate 500 ms window.

* In f95e571d the first host brake packet arrived at 16.427288 s. The first fixed row showing brake was tick 115 at 16.428297 s. Speed peaked at tick 116 and first fell below 0.15 m/s at tick 137.
* In 62bf42e3 the first host brake packet arrived at 15.555351 s. The first fixed row showing brake was tick 119 at 15.562862 s. Speed peaked at tick 120 and first fell below 0.15 m/s at tick 142.

These are sampled controls and rigidbody velocities. The one-tick difference between first brake state and maximum speed cannot identify the exact physics step consuming a particular force.

### Motion versus convergence

* In f95e571d the maximum peer separation occurred at guest playback time 16.384852 s, bracketed by host render times 16.380154–16.392481 s. Guest X was 14.6592 m versus interpolated host X 14.5341 m. This was the first guest brake packet's playback timestamp. First settled stop samples were 17.513048 s host and 17.481411 s guest.
* In 62bf42e3 the peak occurred at 15.574865 s, bracketed by 15.573710–15.580306 s. Guest X was 14.0983 m versus interpolated host X 13.9696 m. The first guest brake packet was logged at 15.506862 s. First settled stop samples were 16.672012 s host and 16.637728 s guest.

Both peaks were near the transition from acceleration to braking. The guest clock is the playback timeline. Subtracting these stamps from server arrival times would not measure packet transit. Settled comparisons use the three corresponding frames in each stable phase. Guest pickup, turns, unloading, payout, active wildlife and internet conditions remain outside these staged loopback trips.

On launch failure, inspect stderr for each retained child PID, status, last marker, available JSON phase and first managed and native error lines. The full role logs are scanned even when JSON is absent. A peer abort can follow a different role's early exit. The offline tests use synthetic reports, including a missing JSON diagnostic and native allocator lines followed by normal output.

## Dock mode and straight regression

Use `--dock` on both launch and replay. Without it the launcher still runs the straight case. Only the first command below starts players.

```powershell
python -B Tools/Multiplayer/road_drive_pair.py --build Builds/CrewPreview --dock
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-5df04bf540d84e6fa1641b0712e0d4d5" --dock
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-9341bd1d3ba4432fa0579a8f1408befa" --dock
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-f7b1d8cd1b074a9094eaf5978d74b16d"
python -B Tools/Multiplayer/road_drive_pair_dock_test.py
```

The default-mode manifest `f7b1d8cd` passed with a maximum settled peer separation of 5.52 mm. Both earlier straight manifests also passed the extended verifier. All six straight and five dock synthetic test groups passed.

Dock mode follows the two Return road bends on the guest's replicated pose. It uses a 3.3 m lookahead, a 0.21 s yaw lead and a speed-dependent braking distance. Cruise targets of 3 and 2.2 m/s are feedback targets. The actual peak speeds are below. The straight mode's Z corridor and X brake trigger apply only to the straight case. Dock mode requires all 11 legs in order, route error at most 3 m, and a stop within 1 m of (12, 3.5) in XZ and 15° of east. The reported error is distance to the current segment. Leg advancement includes a 0.35 m waypoint proximity test, so peaks near 0.35 m need not represent pure lateral drift.

### Closed dock evidence

Both manifests passed independently. Guest 4 used E, W, Space, A, D and G on truck 1. Both sessions used Raptor net ID 20 with distinct cargo receipts, `226ec111b34344b2b181bdc7e3b79703` and `720ab6f18b174a8b8a0890b6a4c42572` respectively. Both retained $100 cash and zero quota credit. No launch occurred.

| Measure | 5df04bf5 | 9341bd1d |
| --- | ---: | ---: |
| First bend peak error, host / guest (m) | 0.34878 / 0.34887 | 0.34988 / 0.34995 |
| Second bend peak error, host / guest (m) | 0.34782 / 0.34781 | 0.34884 / 0.34974 |
| Host peak speed (m/s) | 3.757 | 3.772 |
| Maximum active player input age (ms) | 57.30 | 59.49 |
| Forward / brake packets | 113 / 28 | 106 / 24 |
| Left / right packets | 229 / 167 | 224 / 151 |
| Moving / settled truck separation maxima (mm) | 66.31 / 5.40 | 66.40 / 4.40 |
| Matched / unbracketed guest motion samples | 4,176 / 1 | 3,965 / 2 |
| Host dock X, Z and yaw | 11.9133, 3.4843, 83.20° | 11.7591, 3.4521, 87.07° |
| Host exit to Unload dispatch, scaled seconds | 0.592865 | 0.577248 |
| Host eligible loose ticks | 100 / 100 | 100 / 100 |
| Guest loose and on-pad render samples | 294 / 298 | 289 / 292 |

The verifier compares guest Right minus Left against the outgoing movement X, matches the active command payloads with host receipts and checks received steering against the truck's requested steering. The filtered wheel reached magnitude 1 in each run. Fresh input stayed inside the 300 ms player and 500 ms truck windows. Each run had one entry and one supported exit, with 29 supported host ticks before release. The operator remained off the pad and 3.544 m from the truck at host dispatch. Each fresh G edge sent one reliable Unload for truck 1 at observed revision 4 after the 0.12 s cooldown. Release does not force a field-input packet. The host saw the matching occupied winch before dispatch and revision 5 with empty capacity after dispatch.

### What the first release samples show

| Host observation | 5df04bf5 | 9341bd1d |
| --- | --- | --- |
| Command frame / previous fixed tick | 7186 / 1407 | 7491 / 1372 |
| Command time / first fixed time (s) | 41.330139 / 41.327040 | 41.051774 / 41.047979 |
| Pre-dispatch and first fixed transform XYZ (m) | 10.435, 1.479, 3.063 | 10.256, 1.479, 3.131 |
| First fixed rigidbody XYZ (m) | 11.335, 0.650, −0.109 | 10.939, 0.650, −0.095 |
| Tick window, inclusive | 1408–1507 | 1373–1472 |
| Final host root XYZ (m) | 11.374, 0.398, −0.221 | 10.971, 0.399, −0.208 |

The command callback runs before dispatch. The first fixed observation followed in the same frame, with a fixed clock reading slightly earlier than the frame clock. Use callback order and consecutive ticks to establish sequence. Both first fixed observations already showed an unclaimed dynamic body at the unload location while the transform still reported its bed position. The transform followed on the second tick. Both original bed positions were themselves inside the pad bounds. The 100-tick count includes the first tick and cannot by itself prove relocation.

On the guest, four and three initial samples respectively retained the secured state. The first loose frames (5002 and 4789) still showed the bed root. The next frames showed motion. All remaining loose samples stayed inside the pad bounds. Guest render counts include the final confirmation after the host window and do not correspond one-to-one to host ticks.

The pad check concerns the loose cargo root within the delivery volume. The parked truck was never driven clear and the switch was never used. These runs establish no truck-clearance, payout, skin-clearance or full-hunt result.

## Guest delivery mode

`--delivery` includes the full dock gate and then continues through one launch and one empty retry. Use it separately from `--dock`. Only the first command starts players.

```powershell
python -B Tools/Multiplayer/road_drive_pair.py --build Builds/CrewPreview --delivery
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-1e2982aa451742e0b203968088cdd1b8" --delivery
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-9f67e387b1004367838222aec77aa45f" --delivery
python -B Tools/Multiplayer/road_drive_pair_delivery_test.py
```

The first drive, supported exit, 100 immediate loose ticks and guest replication checks retain the dock gates. The same guest then uses virtual mapped keys and mouse deltas through normal Update. After re-aiming at the chassis with a fresh neutral input, the guest enters again and steers with a new pose history toward (21, 3.5) in XZ. The server requires ground, speed at most 5 m/s, lateral deviation at most 3 m, a clear pad overlap query, a stop within 1 m and 15° of east and a second supported exit. The walk goes via (4, 7), (4, −6) and (5.3, −6) with a 0.45 m arrival tolerance. No post-setup relocation or direct driving commands are used.

In each role JSON, `after` contains the continuation's wire events and `finish` contains fixed observations, transition samples and checkpoints. The server checks the first eligible collider on each switch ray, command freshness, living crew outside the pad and truck clearance. The first success must clear on both peers before another mapped Use, at least 4.05 seconds after launch on each peer's timeline. The response must report an empty pad. Both peers acknowledge the cleared rejection before teardown.

Only the host reads the detached ledger snapshot. The guest links the original receipt and network identity to replicated loose cargo, one destroy message and the resulting cash, quota and launch timestamp. The guest's empty ledger arrays carry no independent receipt evidence. Replication can converge across multiple samples. The server must preserve exactly one matching receipt after payment and after the empty attempt. No contract is selected. This is a staged loopback delivery with paused competing wildlife, outside the scope of autonomous hunts, guest acquisition, bonus payout, internet latency and visual HUD approval.

### Closed delivery results

Both manifests passed independent replay. Guest 4 used truck 1 and Raptor 20 in each isolated session. Network IDs repeated across sessions. The host receipt was `c18cd36d64134c148cec63617f152523` in 1e2982aa and `c9b65224d36744868cd05bafaf0eefa8` in 9f67e387.

| Measure | 1e2982aa | 9f67e387 |
| --- | ---: | ---: |
| Immediate loose ticks on pad | 100 / 100 | 100 / 100 |
| Server first Chassis hit for re-entry (m) | 2.19902 | 2.19928 |
| Grounded second-drive ticks | 298 / 298 | 305 / 305 |
| Peak second-drive speed (m/s) | 2.941 | 2.979 |
| Maximum second-drive player input age (ms) | 57.48 | 55.88 |
| Server first OrbitalButton hit on both presses (m) | 2.25028 | 2.23620 |
| Launch stamp (s) | 59.819415 | 59.322895 |
| Retry after stamp, server / guest playback (s) | 4.12636 / 4.07890 | 4.15269 / 4.10898 |

Each run recorded one destroy broadcast to two observers and one remote receive. Both peers observed “Launched 1 specimen”, cash $100 → $190 and quota credit 0 → 90. The fresh retry produced “Place a loose carcass or fallen crewmate on the pad”. The original launch stamp, single host receipt and balances were unchanged through notice clearance. Both peers completed teardown. Three earlier straight and three dock-only manifests replayed successfully. Four delivery, five dock and six straight synthetic test groups passed.

## Loose pickup through delivery

Use the exclusive `--pickup-delivery` option for a fresh preview or for offline replay of this route.

```powershell
python -B Tools/Multiplayer/road_drive_pair.py --build Builds/CrewPreview --pickup-delivery
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-6fabf97e901042e09317180e263f302f" --pickup-delivery
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-cadaa1ce02774fe8a0d38e5a874727d3" --pickup-delivery
```

Both closed manifests passed independent replay, including role logs, hashes, barriers, distinct empty save scopes and cleanup. The host staged one Raptor on Return road, suspended it for 0.6 s before restoring it for lethal damage, waited two seconds and placed the guest once. Other wildlife stayed paused. The host remained at deployment. The fixture used mapped guest input from loose pickup through the empty retry, with no direct attach, secure or repositioning after setup.

| Measure | 6fabf97e | cadaa1ce |
| --- | ---: | ---: |
| Guest Use hold (ms) | 454.319 | 454.513 |
| Hook first hit, host / guest (m) | 3.12615 / 3.12884 | 3.13835 / 3.13461 |
| Initial host cable gap (m) | 4.99303 | 4.92441 |
| First host tick within 3.5 m | 160 | 156 |
| Previous → crossing gap (m) | 3.50982 → 3.43804 | 3.51573 → 3.44763 |
| Reel commands by crossing / total | 17 / 17 | 15 / 16 |
| Minimum horizontal operator clearance from cable (m) | 1.70006 | 1.70011 |
| Host gap at ready after Reel release (m) | 1.54319 | 1.48679 |
| Peak loaded speed (m/s) | 3.766 | 3.858 |
| Guest first loose sample index after unload, zero-based | 5 | 3 |
| Empty retry after launch, host / guest playback (s) | 4.14548 / 4.10916 | 4.17957 / 4.11603 |

Both peers hit `Root_M` on `SmallTarget(Clone)` in both runs. The check requires the same body and records each limb independently. Guest 4 hooked Raptor 20 to truck 1, walked within operating range, crossed the threshold with Reel held and active, sent neutral and waited for the refresh to expire before Secure. The observed revisions were 1 loose, 2 hooked, 4 secured and 5 unloaded. Neither the crossing nor the later ready gap establishes an instantaneous stop on key release.

### Packet recording boundary

The last `pick.wire` and first `packets` entries were neutral on each peer. Subtracting their respective `time` values within each role gives the following separations.

| Run | Host receipt timeline | Guest playback timeline |
| --- | ---: | ---: |
| 6fabf97e | 317.059 ms | 314.575 ms |
| cadaa1ce | 322.072 ms | 324.030 ms |

`PickupTrial` disables tracking after `pickupEnd`. `Stage` checks retention and cab aim, waits 250 ms and synchronizes at `ready`. `Drive` resumes tracking before the stable start and entry edge. These endpoints bracket a gap in observation. They cannot demonstrate packet loss, continuous neutral input or the absence of other commands between lists.

Both runs retained the same load through both bends and all 100 immediate host pad ticks after unload. After driving clear, the guest activated the switch once and retried after expiry. Both peers observed one despawn, “Launched 1 specimen”, cash $100 → $190, quota credit 0 → 90 and the empty-pad rejection without further payment. The host ledger retained exactly one receipt, `3b38a88299a542f7b7704a642fc2bb97` in 6fabf97e and `468fe07e25064e7c8a9974596cb2bd63` in cadaa1ce. Guest evidence covers replicated identity, notices and totals. The ledger was read only on the host. These staged loopback results exclude autonomous hunting, contract bonuses and remote internet conditions.

## Disconnect while holding Reel

```powershell
python -B Tools/Multiplayer/road_drive_pair.py --build Builds/CrewPreview --pickup-disconnect
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-67ccbf12d8ae4e819d6e3d5c911d6861" --pickup-disconnect
python -B Tools/Multiplayer/road_drive_pair_disconnect_test.py
```

**67ccbf12 passed with the survivor closing into range.** Independent replay confirmed all 27 file hashes and both zero exits. Host 3 started beside truck 1 at grounded XZ (21, 37.2). Guest 4 hooked Raptor 20, walked within operating range and issued two Reel commands. Both arrived. The host signaled departure at pickup tick 119 with a 5.05977 m gap and a fresh active pull. The guest called StopClient with Reel still held, sent no neutral or Secure, and completed offline cleanup. The host regained focus naturally.

The following indices start at 1 in the host's separate `loss.ticks` fixed-step history. Times are scaled game seconds. Removal was already observable at the first sample, so the trace bounds its timing.

| Index | Time (s) | Observation |
| --- | ---: | --- |
| 1 | 12.400 | Guest removed, target 20 still claimed by truck 1 at revision 2, gap 5.05008 m. |
| 25 | 12.880 | First inactive sample, 0.500 s after the last guest refresh. Gap 4.29100 m, speed 2.826 m/s. |
| 44 | 13.260 | First fresh host refresh after 19 inactive ticks. Gap 3.71174 m. |
| 54 | 13.460 | Held and active on the first crossing from 3.52817 to 3.49599 m. |
| 55 | 13.480 | Host neutral, gap 3.46242 m. The previous refresh was still active. |
| 79 | 13.960 | Host refresh expired at age 0.500 s. |
| 80–86 | 13.980–14.100 | Secure cleared the hook at revision 4. The first secured sample was 3.73495 m from the bed anchor. The next six were within 0.000001 m. |
| 87–96 | 14.120–14.300 | Revision 5, same loose dynamic body, no claim, empty capacity restored for ten observed ticks. |

The last refresh timestamp stayed constant through index 43. The smallest gap before the host refreshed was 3.72298 m, outside the 3.5 m Secure threshold. Five mapped host R commands and ten neutral inputs preceded one T at revision 2 and one G at revision 4. The crossing occurred during active Reel. Residual motion after expiry prevents attributing all displacement to that input. If another run begins takeover already inside 3.5 m, the verifier reports that separately.

Cargo ID `8dd1611d566c4fb4bca03feeb89e8c87` persisted. Cash stayed $100, quota credit stayed zero and the host ledger remained empty. This arm ends at unload. It covers an orderly loopback disconnect, with the host alone observing takeover. It does not exercise abrupt transport failure, delivery after departure or duplicate payment. If natural host focus is unavailable, the fixture reports an inconclusive focus failure and does not force focus.
