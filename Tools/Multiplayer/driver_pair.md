# Paired truck exit and seated disconnect

## Optional guest hook check

`driver_pair.py --build <preview-folder> --hook` runs the loose Raptor sequence before the empty driver route. This option is exclusive with `--pose` and `--cargo`. The guest starts last and needs focus for its virtual mapped Use and Release keys. The launcher never forces focus. Both peers create the same empty deck. The host stages a settled carcass and selects a reachable articulated collider. A staging failure gives no verdict on hook behavior.

Use `python -B Tools/Multiplayer/driver_pair.py --verify <closed-folder> --hook` for offline replay with Pillow. Check the role reports under `hook.frames` for the measured shift from the previous observation and from before LateUpdate, raw and presentation gaps, and cable endpoints. Three consecutive settled observations close each phase. The 0.1 mm endpoint gate applies to a settled enabled cable. A disabled line may retain prior coordinates. The comparison uses the nearest measured host frame inside a shared time interval. Cross-peer distances are diagnostic.

**Visual review is separate.** Compare `guest.loose.png` and `guest.unhooked.png` with the guest's aimed prompt and saved key labels at HUD row 620. In `guest.hooked.png` inspect winch status at 581 and Release plus Secure or Reel at 659 according to the presentation gap. These are logical HUD rows, subject to screen scaling. An unrelated light prompt may appear after release. The verifier checks PNG integrity and rejects uniform images. A state pass alone cannot establish legibility, correct text, or a visible cable.

## Closed hook run 6dcb86a8

**State and guest visual review passed.** Offline replay of `%TEMP%/driver-pair-6dcb86a833754ff89ec075976d67d2c3` with `--verify` and `--hook` passed. Independent hashing matched all 69 manifest entries. Host and guest used distinct pinned empty scopes and loopback ports 17985 and 53326 respectively. Both exited with code 0.

Host 3 and guest 4 observed the same Raptor 20, receipt `f444220132d241539e9fc2ee569af006`, on the shared deck. Guest held mapped E for 0.450725 s over 137 pending frames. The host recorded one hook request for body 20, with the same right hip capsule (`Hip_R[0]/CapsuleCollider#0`) under the command ray at 2.975 m. A fresh mapped G edge produced one unhook request against truck 1 at revision 2. Operator distance was 4.438 m. No hand claim, secure, delivery or payout appeared. Cash stayed $100 and quota credit $0.

| Phase | Revision | Host / guest rows | Native guest PNG, 960 × 540 | Visible evidence |
| --- | ---: | ---: | --- | --- |
| Loose | 1 | 103 / 3 | `guest.loose.png`, frame 1668 | Row 620 shows E tap grip, hold 0.45s hook and V drag. Cable absent. |
| Hooked | 2 | 103 / 3 | `guest.hooked.png`, frame 1927 | Gold cable reaches the body. Row 581 shows WINCH / Ready to secure. Row 659 shows T Secure when stopped and G Release hook. Grip prompt gone. |
| Released | 3 | 98 / 3 | `guest.unhooked.png`, frame 2051 | Row 620 restores the same grip, hook and drag text. Cable and winch rows gone. |

Both peers reported target 20 and the truck claim only at revision 2. Recomputing distances from raw vectors gave zero local anchor error across all 313 samples and zero error at both enabled line endpoints across 106 samples at recorded precision. The line retained the old endpoints after release while disabled. Maximum sampled anchor motion was 0.013 mm, with zero measured change from before LateUpdate to frame end. All nine guest observations fell inside their host windows. Nearest timestamp difference peaked at 1.261 ms and paired anchor separation at 5.185 mm. The subsequent empty route passed both guest-only denial checks and seated disconnect cleanup, leaving one host listener and zero guest listeners.

**Limits.** Hooked guest mount distance was 2.957435 m using RecoveryCenter and 3.011624 m using raw Rigidbody COM. Host distance was 2.961753 m. Both guest values fall below the 3.5 m secure threshold, so the visible choice cannot distinguish those calculations or validate the Reel branch. Only the body end of the cable is in frame. This staged, stationary loopback run used virtual keys and short settled guest windows. It does not cover physical input, moving cable alignment, transient frame ordering, forest obstacles or late join. The command evidence comes from fixture diagnostics without a separate packet recording.

## Original empty-truck run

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
