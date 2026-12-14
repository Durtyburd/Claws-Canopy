# Guest contact into natural cover

**Run 2f105065 verified a guest hearing an ordinary Iguanodon step before natural tree cover.** The same actor's voice stopped on the guest. No further step was audible in the recorded listener mix through hide expiry. This evidence is separate from the earlier paired Rex Rest check qjqnlzp9 and solo tree run 084904-925.

## Independent review of the recorded pair

Use the original temporary evidence directory while retained. The review checks the manifest hashes for both reports, the guest trace and WAV. No recordings are copied into the repository.

```powershell
$pair = Join-Path $env:TEMP 'guest-cover-2f10506549244923b89d9a2d40ecdad4'
python -B Tools/Audio/DinosaurSteps/verify_guest_cover.py $pair
python -B Tools/Audio/DinosaurSteps/audit_guest_capture.py $pair
```

The 48 kHz stereo guest WAV has 530,432 frames, SHA-256 `97a7a630ff9b6b8fe6a80662c78d56778615ea9d130dbe096bddb0c9d3e0fc01`. The first 7,168 frames (149.33 ms) are zero, consistent with initial rolling history. The independent script locates the canopy by matching its sample pattern at one second, estimates each channel gain over seconds 1–2 and subtracts the aligned loop. It ranks all 24 source takes over 125 ms at the first strong residual without consulting the receipt for the take or onset. A least-squares cutoff search then uses the full 500 ms template with signed channel gains. The original verifier uses a shorter 70 ms signature and a 50 ms gain fit.

| Measurement | Recorded result |
|---|---|
| Best waveform | Iguanodon_walk_2, correlation 0.9999999 |
| Next two candidates | Iguanodon_walk_1 at 0.96338, Iguanodon_run_2 at 0.90917 |
| Signed left and right gain | 0.200955 and 0.200393 at 21.770 m |
| First frame to exclusive cutoff | 136192 to 144384, or 2.837333 to 3.008000 s |
| Detectable duration | 8,192 frames, 170.667 ms |
| Residual after mute vs predicted remainder | −41.722 dB independently, −41.727 dB in the primary verifier |
| Residual after mute vs first 50 ms | −62.06 dB |

The two dB comparisons sum squared canopy-subtracted samples from the mute cursor to the original clip's end. The predicted remainder is already faint. The residual does not establish that a quieter step kept playing. From the cutoff to the final recorded frame, each channel matched the canopy within 0.5 PCM16 count, consistent with rounding alone.

### Timing and uncertainty

The host recorded actor 8 entering TreeApproach at network time 14.445269 and TreeHide at 18.454043. The guest accepted sequence 1 during epoch 1 and its voice count fell from one to zero on transition to epoch 2. Guest realtime advanced 161.332 ms between receipt and mute. The observed start cursor was 135168, one 1024-frame increment before the waveform onset. These different clocks and sampling points explain why the detectable duration must be measured directly from PCM.

Guest frames 868 and 869 bracket the mute callback by 4.228 ms of monotonic time. Both recorded cursor 144384 and DSP time 9.386667 s. The first subsequent advancing cursor was 145408 at frame 872. Across nonzero history windows, 1,942 cursor deltas were zero, 504 advanced 1024 frames and three advanced 2048. DSP increments showed the same 1024-frame quantum (21.333 ms) and occasional double advances. The equal bracket therefore leaves sub-block timing unresolved. The 8192-frame history length happens to equal the measured step length. It does not establish a buffer duration or latency bound. Runtime queue depth and physical output latency were not logged. No speaker-stop bound can be inferred.

The guest flag first appeared 44.198 ms ahead of the replicated start on its buffered clock and cleared 25.238 ms before expiry. The guest stayed quiet to 2.893 ms beyond expiry. The host flag cleared 4.557 ms after expiry. No additional source start or active voice appeared after the guest mute, including on the final return to epoch 3. One accepted contact cannot establish handling of a second delayed packet, fog transitions, same-frame hiding, or playback on other devices.

## Reproduction

From the repository root, use the archived solo captures for the first command and a matched pair such as the one above for the second.

```powershell
python -B Tools/Audio/DinosaurSteps/test_guest_cover.py
python -B Tools/Audio/DinosaurSteps/verify_guest_cover.py "<paired-folder>"
```

The tests recheck the first guest receipt and mute fields from qjqnlzp9, run 35ee1aa8874f45da81ff1a6f1a3a7a5c. Guest playback to stop measured 93.733 ms. NetworkTime receipt minus host stamp was −56.195 ms. The buffered guest clock explains why this difference cannot be used as delivery latency. There were no old packets after mute. The test separately maps solo frames into an explicitly synthetic two-role timeline without writing reports. With the unchanged 4096-frame cutoff, the recorded mute cursor gives zero relative offset. Moving only the bracket by ±480 frames at 48 kHz gives −10 or +10 ms. The real two-start lamp-off control is rejected. Actor, run, gait, sequence timing, epoch, source lifetime, concealment and hold failures are negative controls.

## Guest recorder integration

The paired fixture owns the recorder instance, timing, owner and JSON. The recorder has no automatic startup, network behavior, scene component, device input or settings changes.

1. On the guest main thread, wait for the local AudioListener and its active ancient_canopy_loop. Construct `new GuestCoverRecorder(listener)`. Keep the master positive and unchanged. The recording ceiling is 30 seconds including the initial rolling window.
2. Call `Sample()` continuously at end of frame, even during barriers. It returns `Ready` once at least one second of stereo history is available. Allow a full stationary second after listener setup before releasing the actor. At a playback callback take the current `Cursor` and independent guest realtime and NetworkTime. The cursor counts stereo frames, not individual samples.
3. On the guest's matching live epoch 1→2 callback only, call `MarkMute()` immediately after Stop. The last accepted observation is `CursorBefore`. The first subsequent coherent observation sets `CursorAfter`, initially −1. Read both values after it resolves. Record `DspBefore` and `DspAfter` as raw local DSP observation seconds, plus the callback time and the actual DSP block size and buffer count from AudioSettings.GetDSPBufferSize. Leave the observations unmodified.
4. Keep sampling through the replicated hide expiry. Capture `hideCursor` at first observed concealment and `endCursor` after the last sample. Use `Rate` and `Export(folder)` for the rate and lowercase SHA-256. Export writes client.listener.wav once in the existing run directory and rejects overwrite. Any recorder exception invalidates the capture.

The cursor interval width in milliseconds is 1000 × (CursorAfter − CursorBefore) / Rate. It can be zero when two observations see the same audio history. That leaves the stop time unresolved within a DSP block. Report the nominal block duration separately as 1000 × blockFrames / Rate. An 8192-frame history is the overlap search window, not the DSP block or playback latency. Extra buffers and an audio device can add delay beyond the game listener. Do not assign an exact speaker cutoff, interpolate a new cursor or subtract guest DSP time from a host timestamp.

### Silent recorder replay

Run `pwsh -NoProfile -File Tools/Audio/DinosaurSteps/test_guest_recorder.ps1` with the original solo 084904-925 WAV present. In-memory doubles supply rolling history and redirect the output stream to memory. All 522,240 frames reconstructed byte-for-byte, including the PCM16 header, SHA-256 `d49330ed1881fd90ee7dba7cb673cc8e648a9e4cf77defac65520e1097311260`. The replay checked an unchanged cursor at 137216, a 2048-frame bracket after a split read, no fabricated data across an overrun, invalid export order, duplicate mute, pause, zero master and muted canopy. This tests collection logic using archived data. It does not verify live guest scheduling or physical audio output.

## Flag loss and buffered clocks

Both reports include top-level `flagLost` and `flagLostRealtime`. Record the first false hide flag after observed hiding, using raw local NetworkTime and monotonic seconds from the same frame. Write zero for both when no loss was observed before collection ended. Do not round an early observation up to expiry. Missing fields or a single zero invalidate the record.

* Host hide must remain continuous through hideStart + 4 seconds. Its first clear is valid at or after that boundary.
* On the guest's buffered network clock only, first clear may occur at hideStart + 3.9 seconds or later. The guest must continue the same quiet observation through at least hideStart + 4. No time is subtracted from the required observation interval. The allowance applies only to the hide flag. It cannot excuse a new voice, different actor, restarted hide or early recording end.
* The verifier preserves raw markers and reports early milliseconds per peer. Null early milliseconds means no observed clear. Top-level guest `dspBefore` and `dspAfter` must be finite, nonnegative and ordered. Equal DSP readings and equal output cursors are allowed.
* Online's launcher owns the continuous frame checks and must validate `host.frames.tsv` and `client.frames.tsv` against the raw markers, owner, hide continuity and absence of further starts. Run its full gate for paired acceptance. The audio module checks sidecars and PCM only. It does not reparse the traces or independently establish a continuous flag from a summary.

The synthetic boundary controls accept exact +4 host and +3.9 guest, reject the preceding representable value on either clock, and reject missing or inconsistent markers, post-recording loss, a short hold, changed identity, playback restart, quiet violations and reversed DSP observations.

## Paired sidecars

Use a fresh isolated window with exactly one grounded Iguanodon walk send and exactly one guest receipt. End after four seconds of replicated hide, before further travel. Keep the original complete paired reports, logs and any full frame traces. These compact sidecars supplement them. Verify teardown and clean logs independently. No synthetic report or cross-run splice qualifies as live evidence.

* `host.cover.json` and `client.cover.json` share schema `cover-audio-v1`, role `host` or `client`, unique matching `run`, positive distinct `host`, `client`, `actor` IDs, species `Iguanodon`, `complete=true`, empty `error`, `rested=false`, and `cover` equal to Tree or Fog. Rest here means explicitly staged Rest. The ecology brain may read Rest while the cover controller moves.
* Both include their own network seconds `started`, `observedHide`, `ended` and the same replicated `hideStart`. Count `quietFrames` and `quietViolations` from each peer's own mute through hide expiry. Count extra sends or starts, lost owner, unexpected reactivation, broken approach or interrupted hide as violations. Retain raw evidence. A count alone cannot independently prove continuity.
* Host includes `sends=1`, `events` in paired_gait_audio.emissions format with epoch 1, `approach` in host network seconds at first natural goal, `mode` TreeApproach or FogApproach, `goal=true`, `hideMode` TreeHide or FogHide and `groundedHide=true`. Preserve the ordinary Ecology phase crossing and all exclusion flags. A watch, cold hide or staged rest does not qualify.
* Guest includes `received=1`, `plays=1` and `receipts` containing the existing paired receipt (actor, species, sequence, eventTime, contact, localEpoch, realtime, receivedAt, playedAt, plays, active, decision, clip, distance) plus `cursor` at start. Copy the local epoch change into `mute` (actor, sequence, previous, current, before, after, starts, time, realtime) plus `cursorBefore` and `cursorAfter`. Require active count 1→0 on epoch 1→2, before natural expiry. Keep both network seconds and unmodified process-local monotonic seconds.
* Guest also includes `hideRealtime`, `endRealtime`, `hideCursor`, `endCursor`, `rate` and lowercase `pcmSha256` of the complete `client.listener.wav`. Use continuous guest game-listener stereo PCM16 at 24, 44.1 or 48 kHz with a still lead-in, continuous canopy and at most 30 seconds total. All cursors count stereo frames from the start of this WAV. Bracket the actual hook with the last prior and first subsequent sampled output cursors. Preserve equal cursors and the raw DSP clock in the supporting trace. Never infer a sample cursor from wall time alone.

## Reading results

Match host and guest by run, actor, species, sequence, event time and contact. Order guest playback and mute using **guest realtime**. Do not subtract peer-local clocks. A guest start while its old epoch is still valid is pre-replication playback. Its ordering relative to host acquisition is unknown without a separate causal marker. A new playback at or after local mute fails even if the sound is faint. Additional receipts require separate review, including suppressed packets. This one-contact check cannot establish stale-packet rejection.

The interrupted-only matcher requires one independently identified source onset before the mute bracket. It estimates the original clip's detectable cutoff using the first 50 ms of gain and the 500 ms source. `relativeToMuteMs` spans cutoff minus the later and earlier cursors. A positive lower bound means an old tail beyond the bracket, a negative upper bound indicates an earlier cutoff, and a bracket containing zero is unresolved within that buffer. Report the value and residual energy, not a blanket silence verdict. A full natural decay can remain a reported tail. A tail reaching the observed hide cursor fails. Zero later matches cannot exclude a very faint or overlapping sound. This diagnostic does not establish speaker latency.

The checks use the existing RPC age gate, a 200 ms clock/cursor consistency allowance and a first hide observation within −100 to +250 ms of the replicated start (no early host observation). These are evidence-quality screens. Preserve both raw timelines if the check rejects the recording. The clock allowances are not measured network bounds.
