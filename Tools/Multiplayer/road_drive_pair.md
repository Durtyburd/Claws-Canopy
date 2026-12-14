# Return road guest drive

Run from the repository root with an approved graphical Windows development preview. Reserve IPv4 loopback port 17985. The guest opens last and must have focus. The launcher never takes focus. Each invocation creates two slotless players with distinct pinned temporary save roots and separate role logs in one new evidence folder. No command alters an existing report.

```powershell
python -B Tools/Multiplayer/road_drive_pair.py --build Builds/CrewPreview
python -B Tools/Multiplayer/road_drive_pair.py --verify "$env:TEMP/road-drive-pair-f95e571df0b74a56b426f086a9fe8552"
python -B Tools/Multiplayer/road_drive_pair_test.py
```

The last two commands are offline. The launcher requires the dedicated `-cs-road-drive-pair` gate. The fixture uses existing CampaignLoopback, SaveCheck, PodPairCheck, RescuePairCheck, DriverPairCheck, GripCheck, DeliveryPairCheck and PlayerReturnCheck helpers. Only the host stages the load. Both players deploy normally before staging. The host pauses competing wildlife, resets the dynamic truck once at (20, .4656, 40) facing west, kills a spawned Raptor and uses TryAttach and TrySecure. The host places the guest beside the supported exit and observes from behind. Guest virtual input uses saved Use, Forward and Brake bindings through ordinary Update. The guest initiates braking from its own replicated X at or below 15. The host signals readiness for exit after a sustained fresh stop. Both peers acknowledge final samples before disconnect.

## Evidence and limits

Each JSON holds a setup and identity record, command packets, end-of-frame samples and, on the host only, fixed-step samples with positive tick numbers. The stable poses are start, cab, stop and foot. The guest has no authoritative controller grounding or truck simulation. Read speed, player input age and truck refresh age from host fixed rows only. Truck age is sampled after driver input refresh. Its value alone cannot establish pedal freshness. Compare input age and active packet order too. The verifier compares the payload sequence from the entry Use packet through the exit command. Idle packets outside those boundaries can differ.

For each settled pose, three samples must keep local bed error below 1 cm host and 5 cm guest and peer truck separation within 5 cm. Both must travel at least 5 m west, stay within 50 cm of Z 40 and stop before X 10. Throttle, explicit brake, at least 15 stopped ticks under .15 m/s and ten supported landing ticks are required. The local bed error uses RecoveryCenter and the truck's transformed bed slot. Motion comparisons interpolate the host render position at the guest playback network time between adjacent samples from cab through stop. Unbracketed samples stay unpaired. Neither moving offset measures contact, rendered skin clearance or one-way latency. The host mixes a physics center with an interpolated truck transform.

**Closed run f95e571d passed offline replay.** Guest 4 used E, W and Space with truck 1 and Raptor 19. Entry hit ranges were 2.307097 m host and 2.307094 m guest. Both traces contained one entry, 27 forward packets, 23 brake packets and one voluntary exit. All 200 sampled fixed ticks were grounded, with 71 powered ticks and 29 supported exit ticks. Peak speed was 7.545 m/s and maximum active player input age was 53.5 ms. Fourteen competing animals were paused. The secured load remained on the host after departure at revision 4. Balances stayed at $100 and zero quota credit.

| Measure | Host | Guest |
| --- | ---: | ---: |
| Travel | 7.43475 m | 7.43000 m |
| Maximum lateral deviation | 0.0802 mm | 0 mm |
| Maximum settled bed error | 0.0043 mm | 11.279 mm |
| Maximum moving bed error | 144.14 mm | 107.23 mm |

Maximum settled truck separation was 6.473 mm. Maximum bracketed motion separation was 125.17 mm over 371 matched render samples with two unbracketed. This was one short staged loopback trip. Guest pickup, turns, unloading, payout, active wildlife and internet conditions remain outside its scope.

On launch failure, inspect stderr for each retained child PID, status, last marker, available JSON phase and first managed and native error lines. The full role logs are scanned even when JSON is absent. A peer abort can follow a different role's early exit. The offline tests use synthetic reports, including a missing JSON diagnostic and native allocator lines followed by normal output.
