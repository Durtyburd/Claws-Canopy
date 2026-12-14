# Listener through rescue and spectating

Review of normal Windows development play, 2026-12-14. Source paths below are relative to Assets/Scripts/Prototype. Existing traces cover parts of this path. None records continuous listener PCM through a change of subject.

## Who hears what

| State | Local camera and listener | Human steps | Dinosaur steps and forest |
|---|---|---|---|
| Living guest on foot | Own viewpoint | Own travel on supported ground, including with the guest controller disabled | Spatial contacts at the local viewpoint, 2D night bed and occasional calls |
| Downed or carried | Follows a living crew member if available during the night, otherwise own view | Own source stops on the first ineligible sample. Neither carrying the body nor following the carrier supplies steps | Same listener follows the view. Death alone does not mute the forest or active animals |
| Late join awaiting deployment | Can follow a living subject. Fallback is own eye height with identity rotation | Silent even with positive health | Same night rules |
| Change subject or follow driver | Selected subject's replicated viewpoint, including resolved truck driver view | No transfer of the subject's footstep source | Existing world sounds can change pan and level. Canopy stays local |
| Revived at pod | Own view at hatch once alive and repositioned | Fresh travel after an observed reset. Deck is unsupported when it wins the ground probe | Night audio continues |
| Settlement and next deployment | Follow ends. Waiting players remain excluded until deployment | No ship steps. Eligible travel anchors again on deployment | End of night stops loop and calls. Animal despawn stops owned voices. New night restarts ambience |

## Source audit

- PrototypePlayer.OnStartLocalPlayer disables non-player camera objects including the forest lobby camera, creates the local view with an AudioListener and attaches ForestAudio and local footstep handling. Remote roster registration, the ragdoll and the backup camera add no listener. PrototypePlayer.Spectator.cs moves the existing camera in LateUpdate using ViewPosition and replicated pitch and body yaw. Driver view depends on resolving the truck. Exact agreement with remote free look is unverified. Normal rescue keeps the player object. Local teardown relies on child lifetime, so this review does not establish listener counts during ownership replacement or reconnect.
- PrototypePlayer.SampleSteps runs locally before follow updates. Ineligible states including death, waiting, jump, driving, ship and inactive night reset an ongoing LocalFootsteps sequence and stop the source. Eligible travel is sampled at intervals of at least 40 ms using a downward support ray. FootstepCadence recognizes terrain, roads and bridge timber. OrbitalArt names the pod floor Deck. Silence there is consistent with surface selection. Remote humans have no playback path, even when the camera follows them.
- ReviveAtPod restores one health and MoveCrew snaps the pose. The host avoids repeating the remote snap. SnapCrewPose itself does not reset cadence. If no rendered sample observes ineligibility, a short correction could retain phase. Large warps and invalid support are guarded. No rescue-generated contact or observed duplicate was found.
- PrototypeHuntTarget.Steps.cs uses one travel RPC path including host, with sequence, epoch, state and age checks. Unreliable delivery, stale events, concealment and local pause can suppress starts. DinosaurSteps keeps fixed world positions and allows up to three voices per actor and twelve total. An active cached listener rejects distances at or above 30 m. Missing listener information bypasses that rejection and triggers periodic lookup. A counted start cannot establish audible output.
- The range check runs on receipt. A contact arriving before LateUpdate changes the view can be rejected near the new subject or accepted near the old one. There is no replay on switch. An already playing 500 ms source can move in or out of earshot as the listener moves. This timing risk is unmeasured. No second playback route was found.
- ForestAudio gates on the local view, listener and active night. Calls are locally randomized, so peers need not match. FieldMenu applies the local saved master to AudioListener.volume and adjusts it via the slider. Follow and rescue do not copy the other player's volume or pause the listener. A zero master can conceal otherwise valid starts.

## Existing evidence

- Rechecked rescue-pair-o0otcyte with Tools/Multiplayer/rescue_pair.py --verify. Both first observed guest deaths passed host-follow camera checks within 0.02 m and 0.2 degrees. Pod and ship recovery passed at 1 HP. Listener co-location follows from component placement. This check measures neither active listener count nor audio.
- Rechecked guest-step-pair-hjme_hok and guest-step-pair-803doc2x with Tools/Multiplayer/guest_step.py --verify. Both passed guest contacts before and after jumping with zero idle, airborne, stopped and host playback counts in the checked windows. Neither tested following a moving subject.
- [Guest cover PCM](DinosaurSteps/GuestCover.md) identified Iguanodon_walk_2 at 21.770 m for 170.667 ms before interruption with continuing canopy. [Rex stereo PCM](DinosaurSteps/RexDirection.md) showed 31.38 to 37.37 dB fitted channel advantage across six lateral contacts. These establish spatial playback under stable viewpoints only.

### Same-host guest rejoin and redeployment

The closed run `same-host-rejoin-5d677d2e761d4b7ab63919fbf58c634b` passed `python -B Tools/Multiplayer/same_host_rejoin.py --verify` including manifest hashes. Guest process 41080 recorded 11 connected checkpoints. At each, SameHostRejoinCheck.View required exactly one enabled listener on the local player's active Camera.main transform. The host stayed ID 3. The guest initially owned ID 4 and acquired a new identity on each rejoin. Before each reconnect the fixture checked destruction of the old guest camera and listener. The two offline rows omit the scene listener check, so their false fields cannot establish silence or a zero listener count.

| Guest cycle | Owner change | Offline to ready | Ready to host follow | Guest frame at both ready and follow |
|---|---|---:|---:|---:|
| First | 4 → 20 | 123.721 ms | 30.501 ms | 137 |
| Second | 20 → 21 | 73.222 ms | 4.989 ms | 173 |

Times are guest realtime checkpoint differences, including fixture waits. Both ready rows already had a local listener and target 0. By the end of that same frame the guest camera matched host 3 while the guest retained ownership. No listener pose was logged at ready. The interval cannot establish a stale position or a missed dinosaur contact.

Owner 21 followed the seated host at frame 258 and returned to its own view in the shop at frame 636. Day-two active was sampled 421.168 ms after shop at frame 717, including a 352.883 ms stability check of local view within 2 cm and input readiness. The walk checkpoint at frame 911 retained owner 21 and target 0. These rows identify player ownership without tracking the listener component's instance ID.

The guest log recorded advancing ancient_canopy_loop starts at master 1.00 after deployment, between each follow and blocked checkpoint, and between shop and active. The four sample cursors were 512, 1024, 1536 and 512 respectively. Each belongs to a separate start. The log contains no listener PCM, continuous listener count, dinosaur cache lookup or step onset evidence. It cannot establish gap length, audible continuity or the outcome of a 30 m range check during rejoin.

## Smallest remaining check

Record continuous guest game-listener PCM and frame markers across a local walking contact, downing, following a moving host, carried body, pod revival, idle deck, known terrain, settlement and redeployment. Track listener instance and enabled count, pose against subject or cab, local source starts and stops, master and canopy sample cursor. Expect one listener, no followed-human starts, resumed local cadence only after eligible travel and uninterrupted canopy until night ends.

For the range boundary, compare the same ordinary animal contact with one viewpoint within 10 m and the other beyond 30 m. Reverse the viewpoints and compare receipt before the switch with receipt after LateUpdate. Log sequence, epoch, receipt pose, admission, voice ownership and matched PCM onset to separate a lost packet, a distance rejection and an existing tail. No runtime changes proposed without that evidence.
