# Compy listener comparison

## Recorded result, 14 December 2026

**Three Compy run contacts reached the game listener during ordinary roam. No walk contact was observed.** In CrewPreview run `20261214-072517-063-UTC`, actor 19 advanced from Z 104.5 to 106.259. The fixture reported a clear path and grounded, unconcealed Ecology movement. The stereo recording contains 384,000 frames at 48 kHz. Canopy alignment gave phase 0.6400 s, rate ratio 1.000000 and gain 0.9999.

| Send | Contact and matched take | PCM onset | Distance | Fitted gain L / R | First 150 ms vs canopy |
|---|---|---:|---:|---:|---:|
| 1 | 4 · Compsognathus_run_2 | 1.85600 s | 4.028 m | 0.633 / 0.633 | −0.28 dB |
| 2 | 3 · Compsognathus_run_1 | 2.17600 s | 4.542 m | 0.621 / 0.621 | +1.05 dB |
| 3 | 4 · Compsognathus_run_2 | 2.51733 s | 5.059 m | 0.608 / 0.608 | +1.39 dB |

All three waveform fits rounded to 1.000. The median margin was +1.05 dB versus +2.61 dB for the earlier T. rex walk. The routes differ in distance, gait, takes and canopy windows. The Compy's fitted gain declined with distance even as the margin increased. This comparison cannot establish a species gain adjustment, detection radius or perceived loudness.

### False attribution checks

Run `python -B Tools/Audio/DinosaurSteps/test_compy_capture.py` from the repository root with the original capture present. The test pins both file hashes and rechecks the unmodified recording first. All seven in-memory controls were rejected.

| Change | Evidence |
|---|---|
| Change only the middle gait to walk | Gait conflicts with contact 3 |
| Change gait, take and code together to walk 1 | PCM independently identifies run 1 |
| Substitute actor 20 for the middle event | Actor mismatch |
| Reverse first and last rows with identical takes | Send sequence mismatch |
| Delete middle log row | Only two logged starts |
| Replace the middle onset window with aligned canopy | Two run 2 matches remain for three starts |
| Reconstruct the whole buffer from aligned canopy | Canopy locks with zero contact matches |

The middle edit replaces a time window including some overlapping tails. The canopy-only control is reconstructed from the source loop. Neither is an independent live negative recording. Actor identity comes from the isolated fixture and consistent event records. A waveform cannot authenticate a uniformly relabeled actor or distinguish two simultaneous animals playing the same take. This short centered host route does not test guest output, lateral positioning, unrelated random calls, stealth transitions, normal encounter frequency or physical device playback.

## Fixture and reproduction

The isolated Windows development fixture uses `-csdev -cs-dino-mix-check -cs-compy-mix` in an audio-enabled stereo player. Without the last flag the original T. rex route and seven-column result remain the default. The Compy fixture writes a separate CompyMixChecks folder next to the player. CAPTURED indicates data collection only.

The listener stands behind a single Compy at X −109, Z 101.5. The animal starts at Z 104.5 and gets one ordinary roam goal at Z 110. Normal steering, animation speed, audio settings and wildlife eligibility apply. After three grounded starts the fixture disables actor updates to preserve the final decay. No device input is sampled. The eight-second listener recording includes canopy and a stationary lead-in.

Run 072125-059 recorded zero sends. The old spawn at Z 100.5 falls within Tall grass 8, which can shelter a Compy through the entire capture. Its failure message used the last contact or spawn position, so the actual movement branch remains unknown. The revised route lies between the grass edges at Z 103.158 and 110.885. Check the CompyMix log for the direct stride probe and half-second motion observations.

Each Compy steps.tsv row contains observation frame, clip, actor, send sequence, Z, 3D distance, mapped contact and independently checked animator gait. Walk uses 1/2 and run uses 3/4. A Compy at the ordinary 1.65 m/s target can exceed its 1 m/s run threshold. Report the recorded gait even if every contact uses the run clips. A run-only recording leaves walk audibility unverified.

From the repository root, substitute the actual run directory.

```powershell
python -B Tools/Audio/DinosaurSteps/verify_dino_mix.py --compy "Builds/CrewPreview/CompyMixChecks/<run>"
python -B Tools/Audio/DinosaurSteps/verify_dino_mix.py Builds/CrewPreview/DinosaurMixChecks/20261214-061539-108-UTC
python -B Tools/Audio/DinosaurSteps/test_dino_mix.py
```

The verifier searches all 24 source clips, checks measured onsets and identities against the log, and reports the first 150 ms of fitted stereo step energy relative to canopy for each contact. No positive margin is required. Unmatched or ambiguous signals fail attribution. The pooled Rex recording measured +4.33, +2.61 and +1.79 dB at 8.12, 9.75 and 11.39 m. Compare actual distances and gaits alongside margins because the Compy route is closer. Synthetic tests identified Compy clips as low as −14.49 dB in the chosen controls, including a mixed sequence spaced 208.5 ms apart. Those controls establish matcher behavior only.
