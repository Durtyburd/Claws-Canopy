# Footsteps against the night loop

**Highest masking risk is crouching on dirt.** The median onset sits 10 dB below the loop. Walking on dirt also falls below it in 71.9% of the sampled comparisons. A lower RMS level indicates potential masking. It cannot establish whether a listener hears a step.

Run `python -B listener_mix.py` here. The script reads the integrated 36 mono takes and stereo canopy loop without playing or exporting audio. PrototypePlayer supplies the local gait and support. LocalFootsteps uses centered 2D one-shots, ForestAudio uses a 2D loop and both follow the same master setting. The comparison excludes calls, other sounds and device processing.

Each row compares the first 150 ms of four takes against 400 stereo mean-square windows spaced 50 ms apart, including the loop seam. Median loop RMS is −29.81 dBFS. Margins are step RMS minus loop RMS with the mono sample copied to both channels. The alternate column discounts the step by 3 dB to test sensitivity to center gain. Neither case measures Unity output. The high band uses a 1.5 kHz high-pass on both signals.

| Surface | Gait | Median margin (dB) | Below loop | Below loop at −3 dB | High band margin (dB) |
|---|---|---:|---:|---:|---:|
| Leaves | Crouch | −5.0 | 100% | 100% | −1.1 |
| Leaves | Walk | +3.4 | 0% | 37.4% | +6.6 |
| Leaves | Sprint | +8.4 | 0% | 0% | +11.9 |
| Dirt | Crouch | −10.0 | 100% | 100% | −11.2 |
| Dirt | Walk | −1.2 | 71.9% | 100% | −3.6 |
| Dirt | Sprint | +3.7 | 0% | 30.9% | +1.7 |
| Timber | Crouch | −5.0 | 100% | 100% | −9.1 |
| Timber | Walk | +3.3 | 0% | 39.7% | −2.1 |
| Timber | Sprint | +7.2 | 0% | 0% | +2.2 |

The highest sample peak was −5.6 dBFS for a simulated leaf sprint. This used one 20-second loop per row, repeating takes 1–4 at nominal 710/480/320 ms crouch/walk/sprint intervals. Other alignments and additional sounds can change peaks.

## Listening checks

1. At the same comfortable master level, alternate stationary and crouching on dirt, leaves and bridge boards for a complete loop each. Check whether individual contacts remain identifiable, especially dirt during louder wind.
2. Walk from the north bridge approach onto the central boards. Check for a clear change from grit to hollow contact on headphones and small speakers. Repeat as a guest. If a step seems absent, check the development playback counter and clip name to separate missed support from masking.
3. Sprint on leaves and then dirt. Check whether the bright leaf transients obscure other audible cues and whether quieter road steps remain distinct. Repeat when a random call overlaps and record that case separately.
