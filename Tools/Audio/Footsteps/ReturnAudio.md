# Solo live delivery audio observations

The Windows development fixture with `-cs-live-wildlife` starts an independent end-of-frame observer in `BeginExposure` and closes it in `EndPlayerCapture`. It adds no waits to the operator route. It reads Unity source state only. The extra ray, formatting and buffered file writes can affect wall time. There is no recording or change to audio, controls, simulation clocks or the objective verdict.

From the repository root, use an existing closed live run folder.

```powershell
python -B Tools/Audio/Footsteps/verify_return_audio.py "<run-folder>"
python -B Tools/Audio/Footsteps/test_return_audio.py
```

The verifier prints independent diagnostics. Use the delivery verifier for the objective. The outcome comes from `wildlife.txt`. An adverse outcome can still have useful evidence through the last observed frame. Check `phases`, `seated`, `exits`, `walks` and `last` for actual coverage. Never infer silence from an unreached phase. A clean `end` closes the audio file even if the operator went down. A short `error` row, missing end, skipped frames or unreadable tail limits the usable interval. Neither terminal row represents a rendered observation.

## Reading audio.csv

- Join on operator, frame and the latest wildlife tick/phase. Setup includes staging and is excluded from route starts and loop windows. A phase label can span multiple rendered frames. Source inspection occurs after LateUpdate. A terminal callback can precede the final rendered frame.
- `view` checks the local active ear on the enabled main camera. IDs expose observed replacements. There is no scene-wide listener count. `floor` and `surface` repeat the player support probe after movement. They cannot establish the exact earlier cadence hit.
- `Played` deltas indicate PlayOneShot requests. `playing` can reflect an older overlapping tail. An unchanged clip name or a tail alone is insufficient. Check `review` for gated or idle starts, mismatched surfaces and four continuous mapped metres without a request. Four metres is a diagnostic heuristic covering about two upright strides at 1.92 m spacing. Unknown ground, relocation and interrupted samples break this comparison. Braking travel in arrive/pause belongs with the preceding walk. Exact counts depend on sampling, resets and corrections.
- `gaps` describes missing or compromised observations. Repeated cursor values across fast frames are normal. For each uninterrupted active interval, compare loop phase modulo clip samples with DSP elapsed seconds times clip frequency. Allow the larger of 50 ms or the configured queue plus two output blocks. Inspect windows spanning at least 250 ms and three such tolerances. Report stalled DSP separately when wall time exceeds twice that window without sufficient DSP advance. A short interval may have no complete window. These diagnostic margins do not establish continuous playback between observations.
- The fixture advances simulation by 20 ms per rendered frame. Player cadence samples after at least 40 ms of simulated time. Compare `seconds.sim`, `seconds.real` and `seconds.dsp` before interpreting overlap. Requests can bunch together or be stopped before mixing. Source and cursor observations cannot establish audible output, mix balance or natural timing.

## Closed close-encounter delivery 20261214-153816-246-UTC

Run the verifier against `Builds/CrewPreview/PlayerCloseDeliveryChecks/20261214-153816-246-UTC`. The fixture reports `player-delivered`, seed 300255404, health 100. The observer recorded 3,303 consecutive frames (3–3305). The final rendered confirm sample was wildlife tick 3111. Tick 3112 is the end marker on the same frame and has no independent source measurement.

| Walk including braking | Horizontal metres | New requests | Support observed at requests |
| --- | ---: | ---: | --- |
| Pickup | 5.36 | 2 | Return road |
| West | 17.92 | 9 | 2 forest, 5 Camp yard, 2 Camp road |
| South | 12.80 | 6 | 3 Camp road, 3 Camp yard |
| Switch approach | 1.44 | 1 | Camp yard |

All 18 increases occurred in walk, with the step source active and matching surface prefixes (16 dirt, 2 leaves). The last short leg can inherit partial cadence. No increases occurred during 1,533 seated observations, either 2.925 m exit offset (frames 1712 and 2085), stationary operations or the launch and retry wait. There were no verifier review flags or evidence gaps within the sampled route.

The local ear and canopy IDs stayed constant, view active, master 1 and pause false. The bed was stopped only at the initial setup sample, then first showed positive progress on frame 8. All 43 complete route windows advanced within tolerance. The final cursor was 430,080 of 480,000 samples at 24 kHz with no observed wrap. The trace spans 66.04 simulated seconds, 17.9492 real seconds and 17.9627 DSP seconds. Loop wrapping is covered by synthetic tests only in this review.
