# Forest footstep auditions

[Play the 24-second comparison](audition/footstep_comparison.wav). Listen for the dry folds of leaf litter and the short hollow decay of timber. Each group alternates gently between left and right. Crouch uses a softer onset and slower weight transfer. Sprint compresses heel and toe contact into a heavier step.

| Surface | Walk | Sprint | Crouch |
| --- | --- | --- | --- |
| Leaf litter | 0–4 s | 4–8 s | 8–12 s |
| Timber | 12–16 s | 16–20 s | 20–24 s |

Each group has four distinct 550 ms mono WAVs in `Assets/Art/Audio/Resources/ForestSteps`. Sprint repeats two takes to demonstrate a longer sequence. The stereo comparison uses intervals of 480 ms walking, 320 ms sprinting and 710 ms crouching for audition only. No animation synchronization, terrain detection or in-game gain is implied.

All sounds use original seeded noise, pressure transients and damped resonances. The generator reuses the study's PCM encoder in `../forest.py`. Run `python -B test_steps.py` in this folder for read-only verification. Run `python -B steps.py` to intentionally regenerate the 25 WAVs. No external packages, recordings or playback required.

The 24 kHz PCM16 comparison peaked at −8.41 and −8.05 dBFS. Tests check SHA-256 against fresh synthesis, uniqueness, format, endpoints, DC, peaks, level order and surface differences. Listening review remains open, especially crouch audibility against the canopy and timber decay under fast steps.

## Local playback

[Road comparison](audition/dirt_comparison.wav) uses four seconds each of walking, sprinting and crouching. Run `python -B dirt.py` to regenerate the twelve filtered dirt takes and this preview. Tests read the 36 runtime stems and both audition mixes. Generators only write audition copies. Dirt RMS measures 4.50–5.21 dB below the matching leaf take.

Run `./test_cadence.ps1` in a fresh PowerShell 7 session. It loads FootstepCadence.cs and LocalFootsteps.cs into memory alongside test doubles. The doubles record local playback requests. They cannot verify Unity physics, import, mixer output or perceived sync.

The player supplies one dedicated source on the local listening view and a dictionary keyed by the 36 stem names without extensions. Supply actual player-root positions after movement, elapsed seconds, active gait and validated support beneath the feet. Gate local eligibility for death, seating, driving, flight and involuntary motion. Reset on warp, ownership changes and respawn. Ground loss drops partial steps. The model accumulates horizontal path length at 1.92 m per walk or sprint contact and 1.42 m crouched. These are provisional values from audition timing at 4, 6 and 2 m/s. Samples over 200 ms apart and implausible displacements reset phase.

Host support can use the active controller after movement. Guest controllers are disabled by PrototypePlayer.OnStartClient. A guest needs independent local support evidence, including checks for slopes, jump clearance, edges and interpolation corrections. This prototype accepts that evidence as input. The local player samples ground support underfoot. Host playback passed on three surfaces. Live guest playback still needs verification. No hearing, warning or network events are emitted.

Surface matching covers the 17 distinct road and shaped terrain names checked in LoggingForestBlockout. Logging hunt spur occurs twice. LoggingBridgeArt draws boards within 6.55 m of the center of each crossing, inside wider collider shoulders. Use the actual support collider underfoot. Unknown surfaces and bridge shoulders stay silent. Recheck names and width if scene geometry changes.
