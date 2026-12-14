# Paired dinosaur gait audio records

The base verifier is independent of the player. The existing paired gait test requires FogApproach and exercises a silent behavior. Its results cannot establish ordinary travel audio.

## Opt-in Windows development pair

From the Unity project, use the dedicated launcher with an already built Windows development preview. Port 17985 must be free for this local pair. Keep graphics and audio enabled.

```
python -B Tools/Multiplayer/paired_step_audio.py --build Builds/CrewPreview
python -B Tools/Multiplayer/paired_step_audio.py --verify FOLDER
```

The launcher creates a unique temporary evidence directory and starts only the host and loopback guest with `-csdev -cs-dino-steps -cs-paired-step-audio-check`, dedicated role, directory and run arguments. Deadlines and cleanup apply to those child handles only. The launcher does not invoke Unity builds. Each peer writes a role log and audio report. A launch or validation failure also writes failure.txt.

The strict fog-rex scenario adds the following evidence to the base format. Use paired_step_audio.py to verify these additional gates.

* A fresh Iguanodon starts at the existing NW route, Z 100.5. The host must observe genuine FogApproach, both peers must observe FogHiding near Z 104 and record the same replicated start. The quiet interval includes the full four-second hold. The fixture checks the animal's send sequence, receipts and independent playback counter for silence. Both peers must confirm removal before binding a different ID.
* A fresh TRex faces away from the crew. The host stages a single Roam goal at Z 110 before release. Steering, AI movement, animator crossing detection, unreliable transmission and playback run normally. Each peer must advance along the route. Host state flags are read on send. The nonzero return of DinosaurSteps.Sample is the phase-crossing and continuity witness. This does not independently measure foot planting.
* Only guest deliveries are counted for the positive playback proof. Each receipt records the branch decision, animal and active guest listener positions and their distance at the RPC. The verifier checks distance against those positions and requires it below the source's 30 m maximum. PlaybackStarts must advance and LastClip must match the Rex walk/run contact. These establish a reported active source start, without proving device output. Host-local echoes cannot satisfy guest evidence.
* The host ends the trial after guest acknowledgment of repeated starts. Receipt collection continues through despawn. The two actors never share a sequence space. The report's actor and species refer to the positive case, while the silence entry identifies the separate Iguanodon. No silent event is transmitted for synchronization.

Run from Tools/Multiplayer with Python 3.10 or newer.

```
python -B paired_gait_audio.py --verify FOLDER --run UUIDHEX
python -B -m unittest paired_gait_audio_test paired_gait_test paired_step_audio_test
```

## Files for one actor lifetime

Use one new folder with exactly one empty `<32 lowercase UUID hex>.start` marker, `host.audio.json` and `client.audio.json`. The optional CLI run argument pins the expected token independently of the folder. Ordinary host.json and client.json files are ignored. No file creation timestamps are used. All clocks below are double NetworkTime.time seconds. Preserve the sender's exact eventTime value through transport and round-trip JSON serialization.

Both JSON objects contain the following fields.

| Field | Value |
|---|---|
| schema, run, role | `gait-audio-v1`, marker stem, `host` or `client` |
| host, client, actor | Three distinct positive uint network IDs matching on both peers |
| species | Same nonempty species key on both peers and every row |
| started, ended | Local recording boundaries, nonnegative and strictly increasing |
| complete, error | Boolean true after final counters are sampled, error empty or absent |
| silence | At least one independently witnessed silent interval per peer |

Each silence entry has a unique string `id`, `start`, `end` and an independently counted integer `sends` on host or `plays` on client. Require zero counts, positive duration, matching IDs and overlapping peer observations. Intervals are sorted, disjoint and half-open [start, end). Include the whole actor's activity in each interval. Observe the same controlled behavior on both peers through fixture barriers. No silent sample should be sent to the client. No duration policy beyond positive common coverage is assumed.

## Records and counters

Host adds `events` and `sends`. Client adds `receipts`, `received` and `plays`. Measure totals independently over the entire actor capture including unexpected playback, with one receipt per delivery. Each array is chronological. The following synthetic fragments show a single event and receipt, insufficient for a pass on their own.

```json
{"actor":17,"species":"Iguanodon","sequence":12,"eventTime":4.0,"contact":1,
 "mode":"Ecology","gait":"walk","grounded":true,"ordinary":true,"phaseCrossing":true,
 "hide":false,"stalk":false,"ambush":false,"attack":false,"meal":false,
 "leap":false,"dead":false,"discontinuity":false}
```

```json
{"actor":17,"species":"Iguanodon","sequence":12,"eventTime":4.0,"contact":1,
 "receivedAt":3.96,"plays":1,"playedAt":3.97,"active":true,"clip":"synthetic-walk"}
```

* Record every actual host send. Contact bytes 1 and 2 mean walk, 3 and 4 run. Sequence is a strictly increasing uint for the captured lifetime. Gaps are allowed. Start a fresh capture before wrap. Host evidence must affirm ordinary grounded Ecology and an actual positive phase crossing. Hide includes approaches, waiting and concealment. Ambush includes silent encounter approach and recovery. Treat uncertain permission as ineligible. Never derive permission from guest animation. These flags are host-side diagnostics only.
* Match each delivery to the host by actor, sequence, species, contact and exact eventTime. Unknown deliveries fail. Missing sequences on the unreliable channel are listed. Two distinct fresh received contacts must each play once. A client play records the actual clip identity, event-specific play count, playback time and observed active source. A clip request or an unrelated playing source cannot establish this. No gain or listener-output criterion is applied.
* The signed receive age may range from −100 through +250 ms inclusive. Require playback at or after receipt and by eventTime + 250 ms. Suppress stale, excessively future, repeated or older-than-last-received deliveries. The preview starts at sequence 1 and advances the receiver high-water mark before checking age. Record suppressed receipts with zero plays, zero playedAt, active false and an empty clip. No deliberately stale packet is required in real runs. Synthetic stale cases are confined to the test module.
* A pass verifies the submitted records. It cannot prove that the recorder saw every send, that a clip fits a species without an agreed catalogue, or that the listener heard sound. Keep recording through the silence window and any pending playback before closing both reports. A missing interval or missing evidence fails.

## Existing timing evidence

Installed Mirror NetworkTime.cs uses localTime on host and the buffered NetworkClient.localTimeline on client. The saved forest scene specifies 60 sends/s, buffer multiplier 2 and dynamic adjustment. The nominal two-interval buffer is 33.3 ms. It does not bound clock differences.

Client minus host in milliseconds, using matching passed report pairs from the local temporary directory. Encounter rows use turn warning, turn clear, missed warning and missed clear in that order. Gait rows use recording start after the bound barrier and observation end on FogHiding.

| Run suffix | Observed differences (ms) |
|---|---|
| encounter g8mhmgl8 | −29.733, +0.943, −50.763, −42.597 |
| encounter lhl0l4bx | +4.316, −10.842, −28.640, −31.503 |
| encounter n9ao74k2 | −11.022, −1.770, −25.779, −34.300 |
| gait 11yegqra | +33.851, −36.881 |
| gait ze81ymtf | −69.191, −35.699 |
| gait zf810iie | −55.418, −30.988 |

None of these 18 observation differences exceeds the preview allowance. Barriers, replication and frame timing contribute to the values. They cannot isolate clock skew or bound future unreliable packet ages. PodPose disconnect logs dt2xeiym and 13i18a32 have repeated RPC hashes and unmatched counts, so they are excluded. Keep 100 ms provisional and review actual signed ages and suppressed counts on the first paired audio capture.
