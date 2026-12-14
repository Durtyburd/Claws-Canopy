# Paired truck exit and seated disconnect

**PASS for CrewPreview run `da771f6300bb4a249ba41818cee721ed`.** On day 1 the guest twice entered the same parked truck. Both blocked exits kept the guest seated. The first retry succeeded after clearance. The second obstruction remained during a normal seated disconnect, and the host regained an unoccupied truck with neutral controls.

## Closed evidence

The offline verifier accepted the original folder. An independent PowerShell read recomputed all 41 SHA-256 entries and checked the exact run token in all 37 signal files. The four remaining entries are two JSON reports and two logs. The manifest itself is outside that hash set. Both reports ended in `clean` with distinct slotless save scopes. Both process IDs matched the manifest and the logs' shutdown data. Both exit codes were zero.

| Observation | Host | Guest |
| --- | --- | --- |
| Process ID | 49536 | 39828 |
| Local gameplay socket | 127.0.0.1:17985 | 127.0.0.1:50766 |
| Network IDs for host, guest, truck | 3, 4, 1 | 3, 4, 1 |
| Denial RPCs received | 0 | 2 |
| Active listeners at each of eight samples | 1 | 1 |
| Camera FOV on foot / in guest cab | 60° / 60° | 60° / 70° |
| Final listeners | 1 with original view retained | 0 with old view and listener destroyed |

The fixture checks the exact generated TargetExitBlocked method, declaring type, guest net ID and component, reliable channel, truck payload and reader exhaustion. The reports retain counts and sampled notice state. Individual RPC payloads are unavailable for independent replay.

### Guest timeline

Times are guest-local unscaled seconds. No interprocess clock subtraction is used.

| Phase | Frame | Time (s) | Guest evidence |
| --- | ---: | ---: | --- |
| park | 156 | 5.630 | On foot, no notice |
| cab1 | 174 | 5.714 | Truck 1, driver view |
| denied1 | 239 | 5.930 | First notice, expiry 8.430 |
| foot | 315 | 6.185 | Truck ID and expiry both zero, foot FOV restored |
| walk | 523 | 6.877 | Guest Z −0.280 m |
| cab2 | 540 | 6.997 | Same truck, no prior notice |
| denied2 | 600 | 7.208 | Second notice, expiry 9.708 |
| steering | 606 | 7.234 | Still driving with second notice active |

The first cleared foot sample came 255 ms after the denial sample and **2.245 s before expiry**. The host saw the driver controller re-enable on foot. The remote controller stayed disabled as expected. The host remained a living observer with its own view. Both peers reported zero camera position error relative to their own local view reference at all sampled phases.

The first guest foot position (−3.158, 150.132, 0.986) was 0.245 m from its recorded starting exit, inside the fixture's 0.30 m allowance. The host recorded (−3.400, 150.100, 1.000) at foot. Both walk samples reached (−3.400, 150.080, −0.280) to three decimals. Forward Z displacement was 1.280 m on the host and 1.266 m on the guest. These phases are barrier-correlated and can fall on different simulation frames.

The host counted 98 marked forward inputs, one neutral and four marked driving inputs. At steering, server steer was 0.625 and throttle 0.375 with brake true. After disconnect, steer, throttle and wheel were zero with brake true. Wheel was already zero in the parked control. The fixture checked the seat was free, the exit still blocked, the old guest absent from server and host client registries, and the original host camera and listener intact. Guest teardown checked offline state, cleared authority and roster, and destroyed old player objects. The final report summarizes those runtime assertions.

## Repeat verification

From the project root in PowerShell, recheck the original closed folder and run synthetic controls without starting a player.

```powershell
$run = Join-Path $env:TEMP 'driver-pair-da771f6300bb4a249ba41818cee721ed'
python -B Tools/Multiplayer/driver_pair.py --verify $run
python -B Tools/Multiplayer/driver_pair_test.py
```

Preserve the original directory name, manifest and all files if archiving. The manifest detects changes against its recorded hashes. It carries no signature or executable hash.

For a new live run, use two rendered Windows development players from a matching preview containing `-cs-driver-pair`, with loopback UDP 17985 available. The launcher creates a new UUID folder and waits for the host before starting the guest. The fixture pins separate empty temporary save roots and deploys both players into a real hunt. The command below starts players and was **not run during the audit**.

```powershell
python -B Tools/Multiplayer/driver_pair.py --build Builds/CrewPreview
```

## Limits

- The gameplay transport uses CampaignLoopback. Both Unity 6000.3.11f1 logs separately report PlayerConnection starting a UDP target information broadcast on `225.0.0.222:54997`. The logs do not establish packet delivery. Both also report a D3D12 info queue query failure. Neither log showed an exception or assertion failure.
- The server staged a kinematic upright truck, a flat elevated box deck at Y 150 and a removable obstruction. This checks real guest command handling, supported exit and control cleanup. Dynamic steering, braking deceleration, sloped terrain, rollover, collision damage and lost transport remain untested.
- Input was programmatic. The notice property and recipient were checked. HUD pixel visibility, physical key bindings, spectator following, concurrent guests and Steam routing remain outside this run.
- Both local canopy sources reported playing and both local step counters stayed zero at all samples. These diagnostics establish neither audible output nor a walking audio regression.
