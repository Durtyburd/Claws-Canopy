# M4 guest steps after driver exit

**Guest steps resumed after the parked truck exit on mapped forest ground.** The follow-up recorded two guest starts before entry and two after exit. The original short deck walk below was unsuitable for testing resumption.

## Closed evidence

On 14 December 2026 the read-only verifier passed, including the evidence manifest and hashes.

```powershell
python -B Tools/Multiplayer/driver_pair.py --verify "$env:TEMP/driver-pair-ef82f2f2836941eb968e2c83700165cc"
```

Host 3, guest 4 and truck 1. Both reports record **guest feet** but each records **its own local step counter**. Only guest.json measures the driver's local footsteps. All eight checkpoints on each peer had steps 0, one active listener and canopy playing. DriverSteps returns −1 if the presenter is missing. Zero means the presenter existed and reported no PlayOneShot requests. The verifier checks the pair and movement. The step and canopy findings come from reading the rows directly.

| Report | Foot → walk frames | Foot XYZ (m) | Walk XYZ (m) | Horizontal displacement | Elapsed |
|---|---|---|---|---:|---:|
| Host | 2657 → 2850 | −3.400, 150.100, 1.000 | −3.400, 150.080, −0.360 | 1.360 m | 0.768 s |
| Guest | 259 → 465 | −3.229, 150.117, 0.990 | −3.400, 150.080, −0.360 | 1.361 m | 0.696 s |

These are endpoint distances in XZ, not accumulated sample travel. Walk commands requested straight travel with no sprint or crouch until 1.1 m past the exit Z, followed by neutral and a 0.35 s settling wait. Host recorded 101 forward inputs and one neutral. Input count and elapsed time do not measure walking distance. The guest foot row still differed from the final exit X by about 0.171 m.

## Ground and cadence

- [DriverPairCheck.Stage](../../../Assets/Scripts/Prototype/DriverPairCheck.cs) runs only on the host. It creates a plain BoxCollider named `Driver pair deck` with top Y 150. No network spawn or guest copy exists in that staging path. The host verified standing room via TryDriverExit. The height check within 0.25 m and enabled host controller do not establish a positive guest support ray. Neither report logs the ground hit, normal, cadence phase or mapped surface.
- [SampleSteps](../../../Assets/Scripts/Prototype/PrototypePlayer.cs) resets the local source and phase when it observes driving. Both foot and walk rows had vehicle 0 and driven false. The guest controller stays disabled by design. A local ray starts 0.32 m above the root and probes down 0.56 m for a non-self hit with normal Y above 0.55. Both guest heights would be in reach of a flat floor at 150 **if present**.
- [LocalFootsteps](../../../Assets/Scripts/Prototype/LocalFootsteps.cs) resets cadence without valid support. Even a local copy of the deck would resolve to Unknown in [FootstepCadence.Surface](../../../Assets/Scripts/Prototype/FootstepCadence.cs). Only named forest terrain, listed dirt routes and the two bridge spans within 6.55 m of center map to leaves, dirt and timber. The four walk WAVs for each of those materials exist under Assets/Art/Audio/Resources/ForestSteps. There is no generic deck fallback.
- Eligible samples occur at least 40 ms apart. The first supported sample anchors position. Walk and sprint require 1.92 m of accepted horizontal travel per contact, crouch 1.42 m. Straight travel over the observed distance alone falls about 0.56 m short of a fresh walk contact even on a mapped surface. The checkpoints cannot reconstruct corrections or intermediate displacements.

## Follow-up on mapped forest ground

Both closed pairs passed re-verification on 14 December 2026. These commands only read the saved evidence.

```powershell
python -B Tools/Multiplayer/guest_step.py --driver --verify "$env:TEMP/guest-step-pair-2yccag_o"
python -B Tools/Multiplayer/guest_step.py --verify "$env:TEMP/guest-step-pair-wxov_tpt"
```

Driver run `ef1d41a87cfb4b3289a29db7b621e301` used host 3, guest 4 and truck 1. The guest walked at X −105 on North shaped forest terrain. Both legs measured 5.28 m along Z. Each contact reported Playing true. Names below omit the common `leaves_walk_` prefix.

| Guest phase | Z start → end (m) | Take at guest Z (m) | Cumulative guest starts |
|---|---|---|---:|
| Approach | 96.000 → 101.280 | 04 at 98.0452, 03 at 99.9195 | 2 |
| Parked, cab, neutral exit | 101.280 → 101.000 via seat | None | 2 |
| Return | 101.000 → 95.720 | 04 at 98.9739, 01 at 97.0780 | 4 |
| Stopped | 95.720 | None | 4 |

The first return contact came 2.0261 m into the walk. The stationary host stayed at zero. Each peer recorded one enabled listener and zero view-position error at all seven checkpoints. The guest vehicle ID progressed from 0 to 1 and back to 0.

### Entry rays

Read directly from each report's entryRays. Both probes used the same parked pose per peer, host frame 3498 and guest frame 774. Only the center aim drove the entry command. The direct box query is diagnostic and does not extend the 4 m interaction limit.

| Peer and aim | Target distance (m) | First non-self hit within 4 m | Direct chassis hit within 10 m |
|---|---:|---|---:|
| Host low | 3.81983 | Chassis at 2.35931 m | 2.35931 m |
| Guest low | 3.81979 | None | None |
| Host center | 3.65836 | Chassis at 2.25958 m | 2.25958 m |
| Guest center | 3.66062 | Chassis at 2.26122 m | 2.26123 m |

The low host hit was only 1.18 mm above the chassis bounds minimum Y. The guest low ray missed even the isolated box. Center first-hit distances differed by 1.64 mm. Both peers recorded the transform pivot and rigidbody at (−101.600, 0.550, 100.000) to 1 mm. The guest truck was present at the lane. The box bounds differed slightly between peers. These measurements reproduce the low-aim discrepancy without identifying its exact cause or recovering the unlogged pose of the earlier failed run.

### Ordinary jump comparison

Run `382b0a0f460c43b58044917714d8ce7e` recorded two guest walk contacts before takeoff (04 at Z 97.9382 and 03 at 99.8642) and two after landing (04 at 105.9140 and 01 at 107.9231). All four reported Playing true on the same mapped terrain. Host, idle, airborne and stopped counts were zero. Both runs establish local source requests and playback state. Neither measured output PCM or speaker audibility.
