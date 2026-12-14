# Driver listener and footstep QA

14 December 2026. No duplicate listener creation path or synthetic contact was found for an observed entry followed by a denied exit or a direct supported exit. A slowly corrected guest pose with persistent recognized support can accumulate a false step in a forced replay. There is no live evidence of that trajectory.

## Current paths

- **Enter and reverse.** PrototypePlayer.CmdAction clears approach movement and assigns truckId. FixedUpdate places the root at the seat. Local LateUpdate runs SampleSteps before FollowCab and camera positioning. A nonzero ID excludes the player even when ViewedTruck cannot yet resolve. The first observed driving frame resets the existing walking sequence and stops its dedicated source. ViewPosition follows DriverViewPosition when resolved, otherwise the player's eye. PrototypePlayer.BackupView creates a mirror camera without an AudioListener. The original local listener and night ambience remain attached to the main view.
- **Denied exit.** PrototypeTruck.TryDriverExit checks the driver side, supported floor and full standing clearance. LeaveTruck returns before clearing the driver or moving the root on failure. Even when the truck continues moving, the ID suppresses local contacts. No new camera or listener is created.
- **Accepted exit.** The server clears the truck ID, normalizes the retained axes for foot travel, moves to the floor point plus 0.10 m and enables the controller. Retained input can cause real travel. The first eligible supported sample anchors fresh phase after an observed driving frame. Driver exit does not use MoveCrew's interpolation-buffer clear. The player prefab uses NetworkTransformReliable with position interpolation. Replicated ID and displayed root need separate observation on guests. The local support ray ignores the player's own hull and still runs with a disabled guest controller.
- **Forced release.** OnStopServer calls LeaveTruck(true) and releases the seat at the authored exit anchor even without standing clearance. A disconnected remote driver's server replica has no local sampling path. Dead players are ineligible. A forced release alone does not mute an otherwise living local player. OnStopLocalPlayer relies on child destruction for listener cleanup. The [same-host rejoin evidence](../ListenerTransitions.md#same-host-guest-rejoin-and-redeployment) checked old listener destruction and one enabled listener at 11 connected checkpoints. It did not disconnect a driver or measure continuous audio. A spectator following a driver uses the existing local view and does not sample the driver's footsteps.

## Silent replay

Run `pwsh -NoProfile -File Tools/Audio/Footsteps/test_driver_steps.ps1` from the repository root. The existing test_cadence.ps1 also passed. The new fixture extracts LeaveTruck, ExposedOnFoot, local dispatch and SampleSteps, using the actual LocalFootsteps and FootstepCadence with clip names and a counting source. It supplies the exit decision, normalized position series and support hits. It does not run truck physics, Mirror, real listener lifecycle or a mixer.

| Input | Result |
|---|---|
| Approach 2 m, enter, move through 12 denied attempts | First request stopped on entry. No further starts or seat release. |
| Allow exit, then move 1.8 m and another 0.2 m | No exit request or old phase carryover. One new request by 2 m. |
| Forced nonlocal disconnect and ordinary dead release | Both freed the seat without a clearance probe or request. |
| Exit over 1–12 equal intervals at 50 ms each, flat road | Zero starts in all 24 walk and crouch cases. |
| Same series, force recognized support at every pose | Zero through six intervals. Seven through twelve produced one walk or two crouch requests per trajectory. |
| Drive ID set and cleared between samples after 1.8 m of prior travel | A 0.2 m correction completed the old phase. This control omits an observed driving frame. |

The level-truck example uses LoggingForestBlockout local seat (−0.48, 0.71, 0.83) and exit XZ (−3.4, 1), with the modeled pivot at road height. Horizontal separation is 2.925 m. A flat road first becomes reachable when root height drops to 0.24 m or less given the 0.32 m probe offset and 0.56 m range. That leaves at most about 0.67 m of the straight path, below either contact spacing. With forced support throughout, seven samples of movement over 350 ms divide the displacement into increments below the 0.48 m correction limit at 50 ms. That timing is a fixture input, not a measured network delay. The missed-entry control also requires an unobserved state despite the 0.12 s action guard.

## Remaining evidence

Before changing behavior, compare a stationary guest exit with held-direction exit after a denied attempt. Capture guest frame order, truck ID, root and support identity, probe distance, contact counter, listener instance and active count, mirror state and host movement. Include a seated disconnect and rejoin to check old listener destruction. Distinguish accepted travel from interpolation by comparing the host's actual post-exit displacement with guest samples. A count alone cannot establish audible output.
