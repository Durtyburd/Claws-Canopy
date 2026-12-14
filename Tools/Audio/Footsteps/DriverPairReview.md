# M4 guest steps after driver exit

**Zero starts are expected in this fixture.** The guest walk was short and the test deck provides no mapped guest surface. This run shows no false start across the observed seat changes. It cannot verify whether guest steps resume after exit on eligible ground.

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

## Remaining uncertainty

The separate `guest-step-pair-hjme_hok` forest control passed re-verification with Tools/Multiplayer/guest_step.py for walking, airborne suppression, resumed playback and stop. It did not include a driver exit. Existing data neither implicate stale suppression nor rule it out after driving. For a discriminating control, compare the same guest walking at least 4 m straight on confirmed mapped ground before entry and after exit, with neutral settling and a fresh anchor. Compare local Played deltas, LastStep, vehicle ID and guest support against a stationary host. A zero count after verified eligible travel warrants investigation. Counters and canopy state alone do not prove audible output.
