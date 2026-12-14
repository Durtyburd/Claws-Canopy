# Solo tree interruption fixture

## Recorded pair, 14 December 2026

**The ordinary contact was interrupted on the approach to redwood 078. No subsequent contact was sent, started or identified in listener PCM through hide expiry.** Both prerecorded solo runs matched Iguanodon_walk_2 at the first grounded Ecology contact with waveform fit rounded to 1.0000.

| Measurement | Lamp off 084853-494 | White after start 084904-925 |
|---|---:|---:|
| First distance | 20.300 m | 20.291 m |
| First PCM onset | 2.730667 s | 2.773333 s |
| Measurable tail from onset | 476.25 ms | 85.33 ms |
| Residual energy after 85.33 ms vs predicted remaining contact | −0.00 dB | −59.06 dB |
| Second contact | Iguanodon_walk_1 at 4.224 s | None |

Treatment actor 7 was playing at frame 1127 (cursor 133120). The lamp changed at 1152, with sight confirmed. Frame 1157 showed TreeApproach with owner voices falling from one to zero and epoch 1→2. The movement branch was TreeApproach even though the underlying activity read Rest. The best fit ended at sample 137216, 4096 frames after onset at 48 kHz. Both frames bracketing the mute had that same sample cursor. The observed wall interval from start to mute was 115.78 ms. The difference between clocks cannot establish exact engine or device latency.

TreeHide began on frame 2186, 4.1173 s after onset by the PCM cursor. The trace remained quiet through the four-second network hide clock and returned to Ecology at frame 3239, epoch 3. The recording ends there. It does not establish that a later ordinary contact resumes, or that a guest or fog case behaves identically.

```powershell
python -B Tools/Audio/DinosaurSteps/verify_cover_audio.py Builds/CrewPreview/CoverAudioControl/20261214-084853-494-UTC Builds/CrewPreview/CoverAudioChecks/20261214-084904-925-UTC
```

Use separate audio-enabled Windows development sessions. Lead owns builds and launches. The test starts a slotless solo host with network listening disabled and checks the slot stays closed. It writes only diagnostic files beside the player. No audio settings, AI behavior or network hooks are changed.

| Mode | Arguments | Output directory |
|---|---|---|
| Matched lamp off | `-csdev -cs-cover-audio-check -cs-cover-audio-control` | CoverAudioControl |
| Active step to tree | `-csdev -cs-cover-audio-check` | CoverAudioChecks |

Each run isolates one Iguanodon, neutralizes needs, and stages one ordinary roam toward the known sight line at approved redwood 078. The player stays on foot with the lamp initially off. About 90 ms after the first observed live walk start, the treatment switches on the existing white lamp. The actor must see the player, choose this trunk, interrupt a live voice on entering TreeApproach and reach a grounded TreeHide. The capture continues to hide-clock expiry. The control leaves the lamp off, requires another ordinary start and records beyond its decay. Any other behavior is a failed fixture, not evidence of a sound leak.

Each timestamped folder contains trace.tsv and listener.wav. Check the matching root result.txt first. Failure runs may include partial traces for diagnosis. CAPTURED still requires independent waveform verification.

```powershell
python -B Tools/Audio/DinosaurSteps/test_cover_audio.py
python -B Tools/Audio/DinosaurSteps/verify_cover_audio.py "Builds/CrewPreview/CoverAudioControl/<control-run>" "Builds/CrewPreview/CoverAudioChecks/<cover-run>"
```

The per-rendered-frame trace stores Unity frame, stereo sample cursor, realtime, network and DSP clocks, actor, actual root and listener distance, grounding, state, movement branch, cover flags, epoch, sends, starts, live owner voices, clip on new start, lamp, sight, hide clock and event marker. The mute marker records the first observed even epoch after travel. Its preceding frame must still have a playing voice. The fixture does not intercept the exact audio-thread stop instruction.

The initial 90 ms search included the cutoff and returned an ambiguous identity. The interrupted-only search now checks all 24 takes over 70 ms. It requires a native-rate correlation above 0.995 and at least tenfold lower unexplained energy than competing candidates. An equal mixture of the two walk takes failed this test. A synthetic 4096-frame cut was recovered exactly. This window was selected after reviewing the capture. The original Rex and Compy modes retain their existing criteria.

The first take, positions and distances must match between arms within 0.5 m. The analysis subtracts the phase-locked canopy, estimates each channel's source gain from the first 50 ms, and finds the least-squares single cutoff across the 500 ms reference. It reports the fit relative to the observed cursor interval, plus canopy-subtracted energy after the mute cursor and the equivalent window in the control. The control must have over 400 ms of measurable decay and the treatment cutoff must be at least 50 ms earlier. These are diagnostic separation checks, not a listener latency specification.

Known synthetic cuts at 100, 150, 200 and 300 ms were recovered at the expected times. The full synthetic take 2 became indistinguishable from zero near 462 ms at its test gain. The estimate describes detectable signal, not source lifetime. DSP history may advance in blocks or repeat across frames. A negative cursor offset is possible. Energy after mute can include previously rendered audio, interpolation error or noise. Treat an extra start after mute separately from an old tail. The check cannot establish physical speaker timing, guest packet ordering, fog behavior or human perception.
