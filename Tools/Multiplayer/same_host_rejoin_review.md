# Same-host reconnect and observer handoff

**Verified on loopback.** The guest reconnected twice to the running hunt, remained an observer through settlement and regained control on the next deployment. See the recorded evidence and limits below.

Use `python -B Tools/Multiplayer/same_host_rejoin.py --build "<preview folder>"` with exclusive loopback UDP 17985. Recheck the printed evidence folder using `python -B Tools/Multiplayer/same_host_rejoin.py --verify "<same-host-rejoin-UUID folder>"`. Run `python -B Tools/Multiplayer/same_host_rejoin_test.py` for synthetic checks without starting a player.

| Existing route | Verified path in the fixture | Remaining gap |
| --- | --- | --- |
| PodPairCheck late / countdown | A new arrival waits through settlement and reaches a separate hatch position. Countdown can finish once the outside survivor leaves. | No prior identity for that process and no owner walk after waiting. |
| PodPairCheck switch | Mouse cycling, renderer restoration when changing target, departing subjects, fallback, settlement and hatch. | The observer itself stays connected. |
| PodPairCheck disconnect | The pilot leaves. The host cancels the countdown and reuses the seat. | The pilot process ends. |
| PodPairCheck host-loss / CampaignPairCheck | The client survives a lost host, clears authority and returns to another host in the ship. Campaign checks restored shop state. | The previous server and hunt no longer exist. |
| RescuePairCheck | A downed guest watches and revives under the same player identity. The optional Reel probe exercises revival generation. | A recoverable body and a waiting late arrival have separate lifecycle paths. |

## Why this matters

PrototypeSessionManager.OnServerAddPlayer calls WaitForDeployment before registering the player during an active hunt. OnStopServer removes the departure from the server list. OnStopClient removes a view roster entry and clears its follow pointer. OnStartLocalPlayer creates a child camera and listener and hides local renderers. A successful return must replace the old identity while preserving the server's session, then preserve the new identity through PrepareForNight(true). A hatch pose alone cannot establish restored input authority, renderer state or listener ownership.

## Recorded run and repeat verification

Run `5d677d2e761d4b7ab63919fbf58c634b` passed the offline verifier. From the repository root, run the following in PowerShell while the original evidence folder is available. Neither command starts a player.

```powershell
$capture = Join-Path $env:TEMP 'same-host-rejoin-5d677d2e761d4b7ab63919fbf58c634b'
python -B Tools/Multiplayer/same_host_rejoin.py --verify $capture
python -B Tools/Multiplayer/same_host_rejoin_test.py
```

Expected output includes `PASS same-host rejoin, host 3, guest IDs [4, 20, 21], starting day 1`. The five synthetic verifier tests also passed. An independent comparison recomputed all 37 SHA-256 file digests, checked all 33 token files, and matched all 13 logged samples per process exactly against the corresponding JSON arrays. The manifest records exit code 0 for both processes. Both logs include input shutdown and a D3D12 info-queue query failure at startup. Neither contains an exception or assertion failure. The manifest covers the evidence files, with no executable digest or source revision.

Host PID 14860 kept identity 3 and local endpoint `127.0.0.1:17985`. Guest PID 41080 stayed in the same process through both reconnects. Both roles reported slotless completion under distinct temporary save scopes.

| Guest phase | ID and local UDP port | Observation |
| --- | --- | --- |
| Initial deployment | 4 on 60047 | Both active on day 1. Guest left while alive. |
| First return | 20 on 60049 | Guest frame 137 recorded waiting at ready, then following host 3 at end of frame. The guest disconnected again while following. |
| Second return | 21 on 60050 | Guest frame 173 recorded the same ready-to-follow transition. ID 21 persisted through the shop and next deployment. |

In both offline samples the host roster fell to one. The guest recorded zero owner, roster and target, with no recorded player camera or listener. Old guest IDs remain in those rows for correlation. Connection cleanup checks run inside the fixture. The sidecars do not enumerate every destroyed Unity object.

The host counted two tagged waiting inputs, one per return. The fixture checked unchanged position and server input timestamp across a physics step. Neither observer had an active rig or controller. The host remained on day 1 with 1,198.819 s left when seated. Seat 1 to the day 2 shop took 2.066 s on the host clock, including the console hold and fixture synchronization. The guest stayed waiting, lost its follow target and reported restored renderer flags. The host's `restored=false` is expected because only the observing guest evaluates that comparison.

At redeployment, stable hatch sampling lasted 355.36 ms on the host and 352.88 ms on the guest. Both recorded host X −9.75 m and guest X −8.25 m at Z −8.95 m. ID 21 was alive with its rig active and controller enabled only on the server. Both reported 2.72 m guest forward movement to Z −6.23 m and no host displacement between active and walk samples. The host counted 126 tagged forward messages and one neutral. These are owner command deliveries, not 126 physical key presses. The initial deployment sampled Y 0.06 m on the host and 0.15 m on the guest at different times. The stable redeployment measurements were 0.1474 m and 0.15 m respectively. This is a movement and lifecycle check without a frame-matched pose or latency measurement.

This single successful run used normal client stops with the host available. It does not cover abrupt transport failure, host migration, Steam invites, physical lobby controls, joins during settlement or save recovery. Keep the original directory and manifest together. A new live run receives a different token, process IDs and potentially different network IDs and guest ports.

## Two-process check

1. Start a disposable slotless CampaignLoopback host and guest on IPv4 loopback port 17985. Keep the same processes, manager instances and server throughout. Pin distinct empty save scopes before the first yield. Record the run token, roles, process IDs, endpoints, host identity, expedition clock, day and original guest ID. Deploy together. Leave the living host in the hunt.
2. Stop only the guest client normally. Save the original connection, roster and view references before stopping. On the host require a single living player, old ID absent and no restart or settlement. On the guest require offline state, cleared authority and spawn registry, empty view roster and destruction of old player-owned views after the frame boundary. A lobby camera is separate.
3. StartClient again on the same guest manager. Sample the first ready local player and first rendered frame, avoiding a wait that could mask brief activation. Require a new owned ID, IsSpectator, no life, no seat or recoverable body, server controller disabled, inactive guest visual on the host and a matching host follow camera on the guest. Check exactly one active local view and listener. Allow connection IDs and client UDP ports to change. Verify a tagged PodInput arrives on the host while waiting and leaves movement unchanged through a physics step. Finish the probe before deployment.
4. Repeat the normal guest disconnect while following the host, then reconnect during that same hunt. This second cycle checks the observer's own cleanup, which the existing subject-loss case cannot see. Preserve the new target's PodRenderState for comparison on settlement.
5. Let the sole living host board and hold the real console. Check the observer remains waiting, does not delay departure, and never becomes active in the shop. On the guest require the follow target cleared, subject renderer flags restored and the local camera returned to its owner. No new countdown or click-cycling scenario is necessary.
6. Deploy once. Require the same final observer ID, now alive and owned, host-side controller enabled, visible remote crew rig, no follow target, one camera/listener and separate stable hatch positions on both peers. Use PodInput forward then neutral, verify server receipt and movement on both peers and confirm the host stayed put. The normal guest controller is disabled on the client. The fixture checks server controller enablement and motion without a separate grounding assertion.

The launcher checks per-cycle barriers, both exits, both logs, process IDs and file hashes. The offline guest rows carry the removed guest ID for correlation. Owner, roster and endpoint are empty there. On connected rows the endpoint is the local socket. Only guest UDP ports may change across reconnects. The host counts the tagged reliable input messages. Guest counters are zero. The two rejected probes use a distinctive yaw and compare the server input timestamp and position across a physics step. A successful run covers programmatic reconnect and commanded movement. Physical input, Steam routing and reconnect during settlement are outside this check.
