# Development check for authored footsteps in a mix

This offline check reads WAV data and prints evidence. It has no recording, playback or Unity hooks. Run `python -B test_pcm_match.py` for in-memory synthetic controls. With a separately authorized, existing capture, run `python -B pcm_match.py "path/to/excerpt.wav"` from this folder. Use standard Python on a little-endian system.

## Future capture requirements

- Use isolated game output after mixing, with both canopy and local steps, at a fixed nonzero master level. Exclude microphone, voice chat, other apps, automatic gain, enhancement, clipping and lossy conversion. Preserve channel alignment. Use signed PCM16 mono or stereo WAV at 24, 44.1 or 48 kHz. Stereo is averaged to mono.
- Supply continuous 5–10 second excerpts within the 1–30 second input limit. Begin with at least one second stationary during an active night. End with at least half a second stationary. Avoid pauses, cuts, fades, calls and changes of output device during the positive trial. Keep reference WAVs from the matching build.
- Include a stationary canopy-only control, then isolated movement trials per surface and gait. Keep contacts more than 250 ms apart. Record the expected gait, support, build and time origin separately. Compare matched clip names and times with development Played/LastStep evidence if available. Recheck a miss with an isolated repeat.

## Interpretation

The script locates the circular 20-second canopy using 80 ms correlation anchors, estimates constant clock drift and gain, then subtracts the aligned reference. It searches a 4 kHz representation for 120 ms step signatures with normalized correlation at least 0.48. Candidates within 250 ms compete for one onset. It then refits local loop phase and requires correlation of at least 0.75 against finer original waveform detail, comparing related dirt and leaf stems directly.

Onset times are relative to the WAV start. A match supports presence of the authored waveform in that mix. It cannot establish player perception, correct support, or exact input-to-output latency. Without canopy lock the result is inconclusive. Zero matches after lock means no signature passed. Loud overlapping sounds, phase cancellation, capture processing, variable drift or different resampling can still hide a real event.

## Synthetic evidence

All 61 inserted steps matched the intended stem within the 2 ms test tolerance, covering all 36 takes. Five canopy controls, including three mixed with the original calls, returned zero matches. Silence and unrelated random noise returned inconclusive. The final seven steps and one calls control used a separate seed and rate after threshold selection.

Tested constant speed ratios were 0.995, 0.997, 0.9984, 1, 1.0017, 1.003 and 1.005. Synthetic master multipliers ranged from 0.12 to 0.8 and relative step multipliers from 0.5 to 1. Fixtures varied loop phase across the seam and used linear interpolation, low additive noise and mono or stereo WAVs in memory. These are sampled conditions, not a guaranteed tolerance range. No system output was captured or heard.
