# Return road guest drive

Run from the repository root with an approved graphical Windows development preview. Reserve IPv4 loopback port 17985. The guest opens last and must have focus. The launcher never takes focus. Each invocation creates two slotless players with distinct pinned temporary save roots and separate role logs in one new evidence folder. No command alters an existing report.

```powershell
python -B Tools/Multiplayer/road_drive_pair.py --build Builds/CrewPreview
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-f95e571df0b74a56b426f086a9fe8552"
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-62bf42e3e9ee4bcb9c953701c03608a0"
python -B Tools/Multiplayer/road_drive_pair_test.py
```

The last three commands are offline. The launcher requires the dedicated `-cs-road-drive-pair` gate. The fixture uses existing CampaignLoopback, SaveCheck, PodPairCheck, RescuePairCheck, DriverPairCheck, GripCheck, DeliveryPairCheck and PlayerReturnCheck helpers. Only the host stages the load. Both players deploy normally before staging. The host pauses competing wildlife, resets the dynamic truck once at (20, .4656, 40) facing west, kills a spawned Raptor and uses TryAttach and TrySecure. The host places the guest beside the supported exit and observes from behind. Guest virtual input uses saved Use, Forward and Brake bindings through ordinary Update. The guest initiates braking from its own replicated X at or below 15. The host signals readiness for exit after a sustained fresh stop. Both peers acknowledge final samples before disconnect.

## Evidence and limits

Each JSON holds a setup and identity record, command packets, end-of-frame samples and, on the host only, fixed-step samples with positive tick numbers. The stable poses are start, cab, stop and foot. The guest has no authoritative controller grounding or truck simulation. Read speed, player input age and truck refresh age from host fixed rows only. Truck age is sampled after driver input refresh. Its value alone cannot establish pedal freshness. Compare input age and active packet order too. The verifier compares the payload sequence from the entry Use packet through the exit command. Idle packets outside those boundaries can differ.

For each settled pose, three samples must keep local bed error below 1 cm host and 5 cm guest and peer truck separation within 5 cm. Both must travel at least 5 m west, stay within 50 cm of Z 40 and stop before X 10. Throttle, explicit brake, at least 15 stopped ticks under .15 m/s and ten supported landing ticks are required. The local bed error uses RecoveryCenter and the truck's transformed bed slot. Motion comparisons interpolate the host render position at the guest playback network time between adjacent samples from cab through stop. Unbracketed samples stay unpaired. Neither moving offset measures contact, rendered skin clearance or one-way latency. The host mixes a physics center with an interpolated truck transform.

## Independently replayed trips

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
