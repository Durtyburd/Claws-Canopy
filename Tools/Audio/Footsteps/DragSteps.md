# Manual recovery footstep audit

14 December 2026. From the repository root run each silent replay in a fresh PowerShell 7 process.

```powershell
pwsh -NoProfile -File Tools/Audio/Footsteps/test_cadence.ps1
pwsh -NoProfile -File Tools/Audio/Footsteps/test_drag_steps.ps1
```

Both passed. The existing cadence check covers distance, gait, support, resets and local requests. Tools/Controls/ServerSprintChecks.cs substitutes the drag callbacks, LocalStepChecks.cs stops at the presenter boundary and FootstepChecks.cs tests hearing thresholds. The new replay connects current grip maintenance, movement decisions, SampleSteps, LocalFootsteps, FootstepCadence and FootstepReach. It uses silent doubles and the 36 ForestSteps clip names.

## Moving with a claim

Tapping Use to latch a grip and holding Drag both establish the same server claim for speed selection. A latched grip survives a released Drag input. Both suppress sprint while held. A failed initial acquisition never establishes that restriction. An existing blocked pull returns from ApplyDragForce after player movement, skips cargo force and retains the claim until another condition ends it.

Each of 16 cases started with a valid claim, full movement input and sprint requested. The player remained pinned for 5 s, then backed up for 3 s on supported Return road dirt. Both grip modes and both clear and obstructed pull paths gave the same contact counts. The stationary segment emitted zero requests in every case. Clear paths called the pull double 160 times and blocked paths zero times.

| Load and stance | Full speed | Distance backing | Local requests | Server FootstepReach moving |
|---|---:|---:|---|---:|
| Small, upright | 1.35 m/s | 4.05 m | 2 walk | 6 m |
| Large, upright | 0.75 m/s | 2.25 m | 1 walk | 0 m |
| Small, crouched | 1.35 m/s | 4.05 m | 2 crouch | 0 m |
| Large, crouched | 0.75 m/s | 2.25 m | 1 crouch | 0 m |

Local steps use measured horizontal travel, including backing or sliding. Stationary samples retain partial phase. Walk and sprint require 1.92 m per contact, crouch 1.42 m. The current local ground ray must select recognized support. Two extra cases substituted an unmapped obstruction for the ground at a pending contact. Both reset phase without a request. An obstacle between hand and cargo does not itself establish what is underfoot.

Server hearing separately uses grounded controller velocity. Upright horizontal speed squared must exceed 1 for 6 m or 22 for 12 m. Crouching gives zero. PrototypeHuntTarget.ListenForCrew has its own state and timing filters. A nonzero reach does not establish a reaction. Remote people have no local step source on this listener.

## Losing grip

The 20 loss cases crossed two grip modes, pinned or free travel and five loss paths. Each began 1.89 m into a walk. No stationary loss produced a request. A fresh release, invalid claim or excessive lag before speed selection allowed the otherwise eligible sprint in that tick. With travel crossing the threshold, each selected one sprint take. Stale input yielded no movement or request. The forced claim loss inside ApplyDragForce after movement retained the already chosen walk gait and produced one walk request when the threshold was crossed. This last case tests ordering only. It does not show how often such an interleaving occurs.

Grip changes neither emit a contact nor explicitly reset phase. SampleSteps runs locally in LateUpdate at intervals of at least 40 ms. A server tick need not correspond to a rendered sample. A guest uses its replicated gait and observed root at sample time. The replay uses 50 ms samples, supplied velocity, support and path results, and a stationary cargo point within leash range. It begins after acquisition and calls release handlers directly. It does not measure live input, claim races, collisions, guest replication timing, audibility or a continuing clip tail.
