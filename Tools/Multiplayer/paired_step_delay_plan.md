# Same-actor delayed footstep test plan

## Recorded evidence

The archived `paired-step-audio-bavcvuvf` pair used run `f6519caadf184b9ea2a4417e7dcc66ca`, host 3, client 4, Iguanodon 20 and Rex 21. Its audio assertions passed. **The overall run fails the completed-log gate.** Host log line 145 records zero remaining voices on despawn. Line 158 then reports a NullReferenceException in Mirror.LatencySimulation.OnDisable at line 109. The guest logged no corresponding exception. The newer cleanup needs its own packaged rerun. The clean original pair `2jm5b9ln` still passes offline verification.

| Observation | Host | Guest |
|---|---:|---:|
| Configured outbound delay on each process | 60 ms | 60 ms |
| Active → quiet, live voices before / after | 1 / 0 | 1 / 0 |
| Sequence 1 playback to cancellation, local realtime | 103.764 ms | 90.596 ms |
| Quiet hook to active hook, local realtime | 576.977 ms | 575.953 ms |
| Quiet frames counted | 70 | 91 |
| Playback starts before / during / after quiet | 1 / 0 / 1 | 1 / 0 / 1 |
| Old receipts after mute | 0 | 0 |

Both contacts were TRex_walk_2. The first was sequence 1 in epoch 1, the next sequence 2 in epoch 3. The guest listener was 13.934 and 15.401 m away. The fog control recorded no transmissions, receipts or starts during approach and the full four-second hold.

| Sequence | Host event time | Guest receipt time | Signed timeline age |
|---|---:|---:|---:|
| 1 | 24.281597 | 24.247067 | −34.530 ms |
| 2 | 26.269355 | 26.213750 | −55.605 ms |

These are NetworkTime.time readings. On the server it is localTime. On the guest it is the buffered snapshot timeline, advanced and adjusted by NetworkClient_TimeInterpolation.cs. Guest-minus-host hook timestamps for epochs 1, 2 and 3 were −47.666, −49.996 and −49.140 ms. Do not subtract process-relative realtime readings across peers. Their clock origins differ.

Mirror's LatencySimulation delays outbound messages on both channels until unscaled time reaches the due time, then flushes in a late update. Incoming data passes through immediately. Host echo uses Mirror's local queue. The guest stack confirms KCP and LatencySimulation.ClientEarlyUpdate. Guest despawn observation took 78.4 ms locally, including the file acknowledgment and frame scheduling. This is consistent with added delay. Neither exact one-way latency nor actual RTT was instrumented. A nominal 60 ms each direction adds about 120 ms to a network round trip. The fixture markers bypass the network. The recorded negative ages do not measure transit time.

## Proposed isolated trials

Keep the existing full-length live-stop trial. It proves cancellation, but it waits for guest playback before requesting silence, so the first packet has already been consumed. Repeating that sequence would exercise duplicate suppression. A new opt-in arm needs a distinct, previously unseen step. Use the current single Rex and scoped 60 ms wrapper, with jitter, loss and random scrambling off.

1. Let a genuine ordinary contact N play on both peers. Arm the guest before the next natural contact, using a barrier identifying the actor and N. Require a single active epoch A and a stable owner. No generated RPCs or changes to production sequence numbers.
2. Intercept **one** guest-bound unreliable batch containing that Rex's next genuine RpcTravelStep, sequence N+1, epoch A. An isolated fixture can decorate the wrapped transport's OnClientDataReceived after connection. LatencySimulation.ClientConnect copies its callback into the underlying transport, so wrapping only the outer delegate after connection misses traffic. Retain the original callback. Inspect using a separate Mirror Unbatcher and NetworkMessages.UnpackId, matching RpcMessage netId, component, function and payload. Copy the entire short-lived segment before returning. Preserve its channel, original batch timestamp, message order and bytes. Do not dispatch it yet. Do not split or rewrite a batch. Log co-batched messages, including time snapshots. Reject an ambiguous batch with multiple target contacts.
3. Let the host's local N+1 echo play. Stage Rest on the host immediately after this echo, without waiting for the held guest receipt. Continue forwarding every other batch and all reliable state normally. In the installed Mirror, NetworkServer.BroadcastToConnection sends EntityStateMessage via the default reliable channel. TimeSnapshotMessage and RpcTravelStep are unreliable. Observe the real guest SyncVar hook for A+1. Confirm the same netId and zero voices. A held packet cannot supply a guest live-stop assertion. Retain that proof in the original trial.
4. After the guest acknowledges the quiet hook, resume the same staged roam on the host. Require reliable A+2 on the guest before release. Never synthesize a hook or change a client clock. Defer release until the reliable callback has returned, e.g. just after the wrapped ClientEarlyUpdate. Forward the saved segment **once** to the original callback on its original channel. Record local monotonic arrival, hold and release times and a byte digest. Restore the callback and dispose of the pending copy on every exit. Discard it on disconnect, despawn or failure.
5. Require N+1 to reach the real receipt branch before a newer sequence reaches that guest. Match host timestamp, actor, contact, packet epoch A and receipt epoch A+2. Record high-water sequence before dispatch, signed age, decision, PlaybackStarts delta and ActiveCount. No new starts or live voices may appear. An absent receipt, lost batch, duplicate decision, changed actor or late release behind N+2 is inconclusive and must fail this trial. Then require a genuine N+2 contact in A+2 to play exactly once on both peers. Verify normal teardown and both complete logs.

### Separate the two rejection mechanisms

* **Expired packet.** Keep the existing quiet duration of at least 500 ms. Require actual receive age above 250 ms and decision `stale`. This proves expiration after resumption. The receiver prioritizes that diagnostic over epoch mismatch.
* **Earlier epoch within the age budget.** In a separate diagnostic arm only, resume immediately after the guest observes A+1. Require the full ordered A → A+1 → A+2 hook history and signed age in [−100, +250] ms at release. Require valid contact, no death, concealment, leap, watching or meal veto, and decision `blocked`. This isolates the epoch barrier. If the measured age is outside the interval the run cannot establish that result. Keep the full-length quiet gate on the original arm. The current general verifier treats fresh blocked deliveries as failures, so the new arm needs its own narrowly matched diagnostic for the held sequence.

The deliverable here is a plan. The captured run had no delayed pre-mute receipt after resumption, and neither proposed arm has been executed.
