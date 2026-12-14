# Dinosaur ground contact study

The later [T. rex listener check](ListenerCheck.md) verified three ordinary walking contacts in a development player. The offline sound design study below covers all six species.

## Preview source pool

Run `./Tools/Audio/DinosaurSteps/test_source_pool.ps1` from the repository in a fresh PowerShell 7 session. It exercises the guarded DinosaurSteps.cs in memory with silent substitutes for Unity components. The earlier listener capture predates pooling.

The caller supplies a nonzero actor ID to Play and calls Stop with that ID on interruption or removal. Stop cancels all of that actor's tails, including paused ones. ActiveCount counts sources reporting playback for that ID. PlaybackStarts and LastClip keep their cumulative diagnostic meaning even after cancellation. The legacy test overload has no actor ID.

Each contact stays at its original world position until finished or canceled. The pool allows three simultaneous contacts per animal and twelve total. Requests over either cap are dropped. When the local camera's active listener is cached, a contact at or beyond 30 m uses no slot. A missing listener leaves the distance unknown and lookup retries at most once per second. Local pause blocks playback while the host can still sample ordinary travel. Listener volume still governs output.

The offline check covers interruption, ownership isolation, saturation, fixed position, reuse, destroyed sources, listener replacement, pause and contact mapping. Actual Unity source lifetime, audibility and network interruption timing still need a development-player check.

[30-second comparison](audition/dinosaur_comparison.wav) · Each five-second block starts with walking and switches to running halfway through. Two alternating mono takes per gait give 24 original contacts. The preview uses slight stereo alternation. There is no ambush cue, listener recording, game hook or change to Iguanodon stealth. Its two examples represent ordinary visible movement only.

| Species | Walk start | Run start | Gameplay mass | Body length | Walk / run cycle (s) | Walk / run bass peak (Hz) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Compsognathus | 0 s | 2.5 s | 55 | 1 m | 0.807 / 0.417 | 108 / 108 |
| Raptor | 5 s | 7.5 s | 55 | 3 m | 0.861 / 0.546 | 88 / 92 |
| Pachycephalosaurus | 10 s | 12.5 s | 55 | 3 m | 1.851 / 0.366 | 70 / 70 |
| Iguanodon | 15 s | 17.5 s | 300 | 10 m | 2.972 / 1.543 | 48 / 46 |
| Parasaurolophus | 20 s | 22.5 s | 300 | 9 m | 2.556 / 1.340 | 54 / 56 |
| T. rex | 25 s | 27.5 s | 300 | 12 m | 2.778 / 2.392 | 40 / 42 |

## Timing and sound design

The PASS rows from `Builds/CrewPreview/GaitChecks/20261214-044400-829-UTC/states.txt` supply playback-adjusted cycle lengths at the speeds exercised by GaitCheck.cs. The preview assumes two evenly spaced, primary weight transfers per cycle. Each block begins 90 ms after its timestamp. This is illustrative pacing. Foot planting, secondary limb timing, transitions and runtime speed variation remain unverified.

The two mass groups sum the serialized rigidbody masses in each target under `Assets/Prefabs/Prototype`. SmallTarget is Raptor and LargeTarget is Iguanodon. Authored body lengths come from `Assets/Data/Creatures/ScaleProfiles`. These are gameplay references. Pitch and decay are artistic choices, with deeper and longer ground vibration for the heavier group.

The generator uses damped, downward-bending resonances, rough soil pressure and short bursts of debris. Compy and Raptor have sharper claw contacts. Pachy has a lower compact strike. Iguanodon has a delayed second pressure pulse, Parasaurolophus a higher resonance and T. rex the deepest lingering impact. No samples from human steps or third-party audio are mixed in.

## Reproduce

From this directory, run `python -B test_footfalls.py` for read-only checks or `python -B footfalls.py` to regenerate the WAVs intentionally. The generator uses standard Python and the original study's PCM helpers in `../forest.py`. It keeps the timing inputs frozen if local build evidence is later removed. Only the trace comparison test skips when that log is unavailable.

All four tests passed with the local trace present. Each WAV matched fresh synthesis by SHA-256. The 24 kHz PCM16 comparison peaked at −8.63 dBFS left and −9.08 dBFS right. Checks cover unique files, duration, silent endpoints, DC, peak range, all 12 preview blocks, source references and sprint versus walk RMS.

The bass measure uses 4 Hz Fourier bins over the first 250 ms. Each dinosaur take had more energy proportionally in 20–160 Hz than the median of the 36 crew takes (63.7%). Dinosaur gait medians ranged from 80.6% to 96.9%. The table reports the median strongest bin across each pair. Numeric separation alone cannot establish recognition or how the lowest impacts translate to small speakers. No playback or listening evaluation was performed.
