# T. rex listener check • 14 December 2026

**All three ordinary walking contacts matched the recorded Unity listener mix.** The offline verifier identified the expected takes in sequence against the continuous canopy. Spatial playback did not prevent identification on this route.

## Captured evidence

CrewPreview run `20261214-060322-228-UTC` captured eight seconds of stereo PCM16 at 48 kHz (384,000 frames). One solo host observed actor 18 moving away from the stationary listener. The development fixture staged ordinary roam from z = 100.5 toward 110 m with the listener at z = 94 m. It required grounded, advancing movement and stopped the actor after the third playback start.

| Sequence | Contact and clip | PCM onset | Listener distance | Fitted gain L / R | Step above canopy |
| --- | --- | ---: | ---: | ---: | ---: |
| 1 | 2 · TRex_walk_2 | 2.56000 s | 8.13 m | 0.533 / 0.533 | +4.33 dB |
| 2 | 1 · TRex_walk_1 | 3.96800 s | 9.76 m | 0.493 / 0.493 | +2.71 dB |
| 3 | 2 · TRex_walk_2 | 5.33333 s | 11.40 m | 0.453 / 0.453 | +1.73 dB |

The verifier searched all 24 authored contacts before comparing the results with the log. Each waveform fit rounded to 1.000. The estimated canopy started 0.6400 s into the loop at a rate ratio of 1.000000 and gain of 0.9999. Step margins compare fitted stereo RMS contributions over the first 150 ms of each contact. The median margin was +2.71 dB. Full capture sample peaks were −13.48 dBFS left and −14.36 dBFS right.

## Limits

- This is one short, nearly centered route. Both channels had equal fitted gains to three decimals. The decreasing gain is consistent with increasing distance. Different takes and canopy windows also affect the margins. This does not establish lateral localization, occlusion, maximum range or an attenuation curve.
- The log records a playback observation cursor and a contact code derived from the clip name. Matching PCM onsets establish signal presence. They do not measure device latency, perceived loudness or foot planting.
- No guest listener, running, other species, overlapping calls, multiple animals or stealth behavior was tested by this capture. It does not establish release-build behavior. No playback or settings changes were needed for this review.

## Recheck the saved capture

From the repository root with the matching source WAVs and local capture available, run the following read-only command.

```powershell
python -B Tools/Audio/DinosaurSteps/verify_dino_mix.py Builds/CrewPreview/DinosaurMixChecks/20261214-060322-228-UTC
```

The fixture's CAPTURED status confirms file creation. The separate verifier returned PASS for the three contacts. SHA-256 identifies the reviewed inputs.

| File | SHA-256 |
| --- | --- |
| listener.wav | `249BC2560706A28BE68660BA07E303A5779AC891F10378053F038628B83C0027` |
| steps.tsv | `0DF03789609C498A689D2B51399C8001BCF216B19A673DE42111B1826AA3CB6B` |
