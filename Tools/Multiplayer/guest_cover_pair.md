# Guest listener at redwood 078

Use `python -B Tools/Multiplayer/guest_cover_pair.py --build "<Windows development player folder>"` with exclusive loopback UDP 17985. Recheck the printed folder with `python -B Tools/Multiplayer/guest_cover_pair.py --verify "<guest-cover-UUID folder>"`. Run `python -B Tools/Multiplayer/guest_cover_pair_test.py` for synthetic trace controls only.

The slotless host deploys both players before the hunt. The fixture stages a single neutral Iguanodon, gives one roam goal and raises the host white lamp after 90 ms of local playback. Natural sight and cover selection must produce an approach to the same redwood and an uninterrupted four-second host hold. The guest stands 1.5 m behind the host with lamp off. The real guest game listener records end-of-frame PCM through its own buffered hide expiry. The launcher verifies the manifest, both logs and exits, then checks trace continuity and delegates the matching sidecars and WAV to Sound's `verify_guest_cover.verify`. Review the resulting relative cutoff interval and residual energy. A successful capture alone cannot establish zero audible tail, transport latency or stale-packet suppression.

## Evidence for Sound

`host.cover.json` and `client.cover.json` follow `Tools/Audio/DinosaurSteps/GuestCover.md`. Host receipts are listen-server echoes. Both include raw local receipt and stop clocks. Client `dspBefore` and `dspAfter` correspond to the recorder's accepted pre/post-stop sample observations. The last prior and first subsequent stereo frame cursors may coincide. `flagLost` and `flagLostRealtime` are the first observed false TreeHiding after a true observation, or both zero if never seen. Only a guest flag clear can lead the clock by up to 100 ms. Epoch changes alone never mark flag loss. The launcher still checks through +4 s, including any frames after an early clear.

Each `<role>.frames.tsv` row represents one rendered end of frame. Numbers use invariant culture.

* `frame actor realtime network dsp cursor` give local frame index, animal net ID, monotonic seconds, Mirror seconds, current DSP seconds and cumulative stereo frames. Host cursor is zero. DSP here is sampled at the trace, independently of accepted PCM windows.
* `epoch sends receipts plays active` give observed audio epoch, cumulative send callbacks (host only), receipt callbacks, playback starts since baseline and live voice count for this actor. The quiet suffix begins with the first sample after the local 1→2 callback.
* `mode goal hiding hideStart` give movement branch, presence of the AI cover goal, current TreeHiding and replicated start seconds. Only host mode and goal describe authoritative movement. The start field can reset at expiry.
* `groundedGuest` is the server's TreeStanding observation. Client rows use −1 because its controller is disabled. `steps` is the local player's footstep count since baseline.
* `guestX/Y/Z`, `earX/Y/Z`, `forwardX/Y/Z` and `x/y/z` give guest feet, local listener position, listener forward direction and animal feet in Unity world space. Uppercase axis suffixes are separate columns. `white` is the host white lamp state. `phase` is the fixture phase before processing the row.

Startup, capture, teardown and analysis can fail independently. Retain both logs, reports, traces, any WAV and the launcher manifest together. No retries or cross-run stitching are performed.

## Recorded pair audit

Both local runs assigned host 3, client 4 and Iguanodon 8. Each had one sequence 1 contact 2 and matching Iguanodon_walk_2 echo and guest start. The run token and event timestamp distinguish these separate events. All times below use each process's own realtime for voice lifetime and its Mirror clock for hide timing.

| Run | Host stamp (s) | Host / guest live (ms) | Replicated hide start (s) | Guest flag loss vs expiry (ms) | Last guest sample vs expiry (ms) |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2f10506549244923b89d9a2d40ecdad4 | 14.281252395 | 165.344 / 161.332 | 18.454042900 | −25.238 | +2.893 |
| ced97c4cc2944919b75f892c60d2d2a9 | 15.417719204 | 175.768 / 188.622 | 19.600839902 | −39.106 | −39.106 |

In 2f105065 the host first observed the end 4.557 ms after expiry. The guest first saw hide 44.198 ms before the replicated start on its buffered timeline. Frame 2675 showed epoch 3 together with the first false flag. Seven cleared samples through frame 2681 retained one playback and zero active voices. All 1,578 host and 1,813 guest quiet rows retained the same actor, one receipt and no active voice. The stationary guest measured 21.77 m at receipt. The 48 kHz WAV had 530,432 frames. Sound's best cutoff was frame 144,384, coincident with both mute cursors, with residual −41.73 dB versus the predicted continuation. This is buffer-level agreement. The guest's −56.379 ms receipt-minus-stamp is a clock difference. Both processes exited zero, both shutdown logs and the hashed manifest verified.

In ced97c4c frame 2553 also showed simultaneous epoch 3 and false hide with no active voice. The earlier fixture rejected that transition before counting the last row. There were 1,690 post-mute guest rows and 1,689 counted quiet frames. The host observed the end 0.228 ms beyond expiry, then cancelled during export. Both failure markers and abort remain. Shutdown appears in both logs, but no final manifest, guest WAV or confirmed guest end exists. The failed run cannot demonstrate silence through expiry.

Offline verification rejected eight in-memory mutations of the passing traces, one per role for each of an additional playback, active voice, changed actor and removed last row. The truncated cases also adjusted the reported quiet count and end clocks. Neither original directory was changed.
