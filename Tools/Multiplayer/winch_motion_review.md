# Guest secure readiness · RecoveryPromptReview #5

**Updated source passes the guest regression offline.** The test copies the real `_motionBlocked` SyncVar and exercises the new guest HUD branches. Host actions still check instantaneous squared velocity. A separate rounding probe identified a narrow host HUD discrepancy below. No real packet delay, gameplay input or truck physics was measured.

From the Unity project root run `pwsh -NoProfile -File Tools/Multiplayer/winch_motion_test.ps1`. It reads all of PrototypeWinch, extracts RecoveryHint, HookBlockReason, SpeedMetresPerSecond and the player freshness and Reel refresh predicates, then executes them in memory with the doubles in winch_motion_harness.cs. These supply clear rays, synthetic velocity, clock, input state, target proxies and full observer copies of the fields marked SyncVar. The test does not start Unity, invoke Mirror serialization or create a network connection.

## Regression results

| Case | Result from the extracted code |
| --- | --- |
| Initial state | OnStartServer refreshes MotionBlocked on a reused empty winch. Guests block new hooks above the threshold even without an active target. |
| Speed boundary | At ±.999 and ±1 m/s the guest shows the close secure action and the host accepts it. At ±1.0001 or (.8,.8,0) m/s, the guest reports stop and the server rejects. The guest proxy stays stationary. |
| Before next fixed step | With the last bit clear, new motion immediately blocks live host hook and secure. With the last bit set, a return to exactly 1 m/s allows both actions even before republishing. The prior stop status can briefly accompany the live secure action. |
| Reel and release | Moving active, idle and expired requests all show stop with release available and no ready label. At rest with a 4 m gap, a t=0 request still reels at .499 and expires at .500. Tested normal release, no further operator ticks after simulated disconnect and direct Reel(false). |
| Missing input, operator still present | A .28 s refresh is eligible. At .31 s the input is stale. Active at .76 and expired by .80. This can approach .3 + .5 scaled seconds from last input, depending on ticks. |
| Pause and join | No fixed step means no expiry or new motion sample. A newly created guest with a moving snapshot warns even if the guest proxy estimates a different range. Missing target suppresses the row with empty cargo. |
| Hook loss | At 35 m the 30 m cable's 1.15 multiplier releases the hook. Delivery clears the target but can leave raw ready text. No visible recovery action in either empty case. |
| Cargo control | Small → large → small using real release, attach and secure methods with no intermediate observation keeps count one, changes CanFit and preserves unload even at speed. Final unload removes the hint. |
| Synthetic delay | Holding each edge for 60 ms produces stale permission on start and stale blocking on stop. Guest prompts correct on delivery. A motion pulse between snapshots can be absent from both endpoint states while an intervening secure still fails. |

**Precision diagnostic.** In the harness, velocity (1f, .0004f, 0) yields float squared speed 1.0000001 and magnitude 1. The squared comparison blocks the guest and TrySecure. The host HUD comparing magnitude still offers secure. The stub uses a square root rounded to float, so confirm Unity's native behavior separately. Both host HUD branches can use the exact same live squared comparison as the commands without using the delayed bit. The probe prints the host outcome to permit that change.

## Why the signal matters

Before the fix, the extracted four-field winch at a 2 m gap changed no SyncVar when idle speed went from 0 to 1.01 m/s. A secure attempt failed, then the next idle tick overwrote the stop message with “Ready to secure”. A status-only correction would still have left the guest action hint and empty hook decision unresolved. Driver, reverse, charge, lights and health do not distinguish stationary from rolling. Remote truck bodies are kinematic.

The updated winch samples the same squared threshold in OnStartServer and FixedUpdate before processing the hook. The HUD reads the guest bit before status and before offering a new hook. Release and unload remain available. A disconnect stops the operator refreshing the request without cancelling another teammate's refresh.

This solves motion eligibility only. If exact remote secure range must also be guaranteed, use an authoritative range classification tied to the current hook and read it with the same winch state. A local COM estimate can disagree even at zero speed. Current action commands also resolve the current nearest winch on receipt. No HUD signal reserves the hook.

Both scenes serialize sendRate 60 and winch syncInterval 0. Fixed Timestep is .02 s. Nominal cadence contributes up to roughly one physics tick and one send interval before transit, plus frame scheduling, delivery, queuing or retransmission and guest presentation. These are not latency bounds. Mirror uses reliable observer state for initial spawn and subsequent changes. It may coalesce intermediate transitions. A boolean changes only on threshold crossings and needs matching builds. A constant 60 ms hold above is synthetic, independent of any configured transport. During a scaled pause Mirror's unscaled clock can continue delivering the most recent state while FixedUpdate stops.

Relevant source: `Assets/Scripts/Recovery/PrototypeWinch.cs` (TryAttach, TrySecure, Reel, FixedUpdate, ClearTarget), `Assets/Scripts/Prototype/PrototypePlayer.cs` (ReceiveMovement, FixedUpdate, OnStopServer), `PrototypePlayer.Hud.cs` (RecoveryHint, HookBlockReason), `Assets/Scripts/Vehicles/PrototypeTruck.cs` (OnStartClient, SpeedMetresPerSecond), `Assets/Mirror/Core/NetworkServer.cs` (SendSpawnMessage, BroadcastToConnection, NetworkLateUpdate), and `NetworkConnection.Send`.
