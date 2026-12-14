# Driver cargo pose diagnostic

## RecoveryCenter verification

New live `--pose` captures require `driver-pose-2`. Each peer report pins its sidecar format. Each fixed and render row must have a single active enabled non-trigger root capsule among the non-controller root shapes. The verifier requires the observed `recoveryCenter` within 0.0001 m of the host's raw world COM or the guest's transformed capsule center on the same row. Phase maxima appear under `host.maxRecoveryVsWorldCom` and `guest.maxRecoveryVsCapsule`.

For both measured and nominal time comparisons, `meanSigned` and `maxNorm` include `recoveryCenter` (guest minus host presentation) and `guestRecoveryVsHostCom` (guest presentation minus original host world COM). Cross-peer errors remain diagnostic. The historical v1 runs below have `recoveryCenterVerified=false` because they predate observation of the property.

## Closed v2 runs after active hull discovery

Offline replay with `driver_pair.py --verify <folder> --cargo <arm> --pose` reproduced the small negative and both passes. Folder names below omit the common `%TEMP%/driver-pair-` prefix. All three recorded body 20, generation 3. Counts are fixed/render pairs per peer. Distances are metres, with fixed first and render second. Cross-peer maxima use measured timeline brackets.

| Run and arm | Host / guest pairs | Maximum guest error against its capsule | Maximum raw world COM gap | Maximum RecoveryCenter gap |
| --- | ---: | ---: | ---: | ---: |
| `1b74ca66205e4d7391e1091b9f562552` small, rejected | 38 / 25 | 0.960416 | 0.964982 / 0.964982 | 0.964982 / 0.964982 |
| `909f23bc56804aee812cc7b4e6b411e4` small, passed | 39 / 26 | 0 | 0.964982 / 0.964982 | 0.007218 / 0.007218 |
| `61e5fa2086294a3d82bc5989dab2ba4c` large, passed | 39 / 25 | 0 | 3.405238 / 3.389955 | 0.054388 / 0.038713 |

**Negative control.** The verifier rejected guest fixed pair 0. Independent inspection found all 50 guest rows exceeded 0.1 mm and returned the guest raw world COM. All 76 host rows matched host world COM. The failed run's cross-peer numbers were computed separately from its sidecars for diagnosis. Every guest row in all three runs showed a disabled non-trigger Dinosaur placeholder capsule with no attached body and one enabled root-owned Root_M capsule. Earlier spawn discovery included disabled shapes by parent Rigidbody, so the placeholder could disqualify a single live capsule. The captures establish the fallback during measurement. They do not directly record the spawn traversal.

**Current path.** `PrototypeCorpseHull.Activate` enables the shapes and resets mass properties before calling `CacheRecoveryCenter`. Discovery now filters by enabled state and actual attached Rigidbody. Both successful runs matched all host rows to raw world COM and all guest rows to the transformed capsule center exactly at recorded precision. Guest local COM remained zero. The change corrects the presentation reference while leaving the measured physics discrepancy visible.

All guest samples had measured brackets. Mean signed guest minus host presentation XYZ was (+0.005769, −0.002075, −0.003810) for both Raptor phases. TRex means were (−0.011151, −0.005148, −0.017052) fixed and (−0.008151, −0.004398, −0.009740) render. Maximum nearest-host time differences were 20.14 / 19.05 ms for Raptor and 29.83 / 30.00 ms for TRex. Nominal root timing changed TRex peak gaps to 0.027501 / 0.024740 m. Its rendered pivot separation still reached 0.672133 m at render. The test covers parked cargo after hull activation. Moving-truck presentation, late join, mesh agreement and HUD decisions near range boundaries remain unverified here.

## Historical v1 closed run findings

**Both cargo routes passed. The guest reported zero local COM in every capture.** On both guest rigs, Rigidbody.worldCenterOfMass coincided with Rigidbody.position throughout. Both peers had automaticCenterOfMass enabled, the living controller disabled and exactly one enabled active non-trigger capsule attached to the root rigidbody. Its transform was Root_M below the visual hierarchy. No paired shape flag or owner differences appeared. These measurements establish the source of the numerical discrepancy in the COM calculation. They do not establish why the engine returned zero on the guest.

The closed folders are `driver-pair-9c45bba4f66446baa84667d795a71ed5` (small Raptor) and `driver-pair-3e96e92d6eed40dd9ba1d80e88cd7be9` (large TRex). Both passed arm-specific `--verify` with `--pose`. Each contained 39 host and 26 guest fixed/render pairs at ragdoll generation 3. Both phases matched all 26 guest observations against host brackets. The following are measured server-timeline comparisons. Values in parentheses are signed XYZ metres, guest minus host unless explicitly labelled.

| Quantity | Raptor | TRex |
| --- | --- | --- |
| Guest timeline inside host render window (s) | 15.0233–16.3290 inside 14.5472–16.5693 | 14.7361–16.0204 inside 14.2669–16.2459 |
| Maximum nearest host time difference, fixed / render (ms) | 37.39 / 38.50 | 14.40 / 14.17 |
| Host local COM, constant | (−0.090014, +0.813095, +0.503174) | (−0.310691, +3.337708, +0.269613) |
| Host local COM magnitude (m) | 0.960422 | 3.362962 |
| Mean ΔRB origin | (−0.004157, −0.002075, −0.004714) | (−0.004429, −0.020410, −0.007506) |
| Mean Δworld COM | (+0.909999, +0.279984, +0.080000) | (+1.406030, +0.307701, −3.001902) |
| Mean ΔRB origin minus rotated host local COM | (+0.909999, +0.279976, +0.080000) | (+1.406030, +0.307701, −3.001902) |
| Mean signed zero-guest residual (µm) | (+0.268, +7.422, +0.185) | (+0.063, +0.224, −0.229) |
| Maximum residual norm, either phase (µm) | 7.43 | 7.75 |
| Δworld COM norm range (m) | 0.955453 constant | 3.358729–3.377994 |

The COM and RB-origin results above agree across fixed and render samples. Since the measured guest local vector is exactly zero, the full residual equals the zero-guest residual. The residual measures agreement with the decomposition, not an independent test of the cause. Both arms used a 0 s adjustment and 0.016667 s root offset. The nominal offset sensitivity check also retained all 26 render matches per arm. Mirror can hold or rewrite snapshots, so a bracket match does not imply an identical transmitted pose.

**Stationary bed.** Neither peer's root, RB origin or world COM drifted during the sampled interval. The guest held one root snapshot. Its bone playback cursor exceeded the newest sample on 22 of 26 render observations. The host bed gap was below 0.000001 m. Guest-minus-host root distance was 0.006619 m, and the maximum rendered pivot separation was 0.008184 m. Within each peer the Transform and RB origins coincided. The stable 0.955453 m COM discrepancy cannot be explained by the measured root motion or root interpolation alone.

**Dynamic tow.** During the longer host capture the TRex root moved up to 2.182 m from the first rendered sample. Guest Transform versus RB origin reached 0.011703 m at render and was zero at fixed sampling. Between peers the maximum rendered root distance was 0.056634 m and the largest rendered pivot distance was 0.639656 m. Different sampling times, delayed bone playback and different local bind poses may contribute. The COM arithmetic does not resolve the pivot gap. A parked truck with a moving articulation provides no evidence of road towing or visible mesh agreement.

## Candidate guest anchors

The comparisons below use the enabled solid capsule whose attached rigidbody is the cargo root. Its authored center is in **capsule transform space**. The offline calculation compares its recorded world point, `capsule.transform.TransformPoint(capsule.center)`, with the host's local COM projected through the guest's measured root position and rotation. Both recorded root scales were effectively unity. Distances are maxima across the measured render brackets, except the last row which includes both phases.

| Comparison | Raptor | TRex |
| --- | ---: | ---: |
| Guest capsule center to host world COM | 7.706 mm | 24.941 mm |
| Host local COM projected on guest root to host world COM | 7.707 mm | 24.942 mm |
| Guest capsule center to that same guest-root projection | 8.24 µm | 8.00 µm |

**Recommendation for current HUD and cable consumers.** For a remote dead body only, cache the unique root-owned solid capsule and read its transformed center once the replicated parent pose has applied. Recheck owner, enabled, active and trigger state. Avoid selecting the controller, the first arbitrary child or a disabled collider's bounds. If the rig is ambiguous, preserve existing behavior and flag it for review. Use one presentation anchor consistently in PrototypePlayer.Hud range checks and PrototypeWinch.LateUpdate. Leave the authoritative winch, hand physics, body COM, collisions and root transform untouched. This is a no-payload option for these two measured rigs. It would leave the raw guest Rigidbody COM diagnostic at zero. A follow-up should measure the chosen anchor separately. Neither run tested live cable alignment or other species.

**First bind and late join.** On server death, PrototypeHuntTarget disables the controller and activates PrototypeCorpseHull, which enables the hull and resets COM before ragdoll activation. On a remote player the controller is disabled by OnStartClient. Hull activation and ragdoll activation run from separate LateUpdate methods. PrototypeCreatureRagdoll.Activate constructs CarcassSkin, whose BindFall uses world COM for the root weighting site. The subsequent SampleRemote applies reliable intermediate parent poses and sampled joint poses. A later anchor correction cannot retroactively change weights already baked. Mirror can deserialize an already-dead spawn before OnStartClient. A stored baseline alone does not show that its transforms were applied before binding. Both measurements start after securing, with the guest already connected at death. Neither capture sampled the first bind or a late join.

**If first-bind accuracy or compound rigs are required**, prefer a server-local COM vector carried in the existing reliable active ragdoll baseline, including initial spawn and generation refresh. A full Vector3 adds 12 payload bytes per active baseline and requires matching reader and writer builds. Cache it by generation, handle missing or inactive state, and ensure it is available before the first guest skin bind. Pass the resulting guest-root world site explicitly to the presentation code. Do not assume a later automatic COM reset will preserve a rigidbody assignment. This option removes dependence on a single local hull, but it cannot synchronize two independently sampled death meshes or fix parent-pose timing on its own.

For either option, verify an existing observer at death and an already-dead late join separately. Record hull activation, parent baseline application, first bind root site, next fixed and rendered poses, and the first cable/HUD sample. The measured parked results do not justify changing authoritative physics, bind weights or pass tolerances.

## Running the diagnostic

Use a Windows development preview with the opt-in fixture. Run the parked small load first. Reserve gameplay loopback port 17985 for one pair at a time.

```powershell
python -B Tools/Multiplayer/driver_pair.py --build Builds/CrewPreview --cargo small --pose
python -B Tools/Multiplayer/driver_pair.py --build Builds/CrewPreview --cargo large --pose
```

The launcher prints the new evidence directory. To recheck a closed folder, pass that exact path to `--verify` in place of `--build Builds/CrewPreview` and retain the desired cargo arm and `--pose`. Without explicit options, verification infers them from the manifest. Old reports remain readable. A historical run without both pose files cannot satisfy `--pose`. Synthetic tests run with `python -B Tools/Multiplayer/driver_pair_test.py`.

## Capture interval

The opt-in branch runs between the existing loaded barrier and second guest cab entry. Both peers bind to a single secured body and operation revision. The host records a fixed/render pair before signalling start. The guest allows 0.5 s of real-time warm-up and records until both guest timeline series span at least 1.25 s. The host continues briefly after the guest end marker. Each peer records at most 80 pairs, targeting approximately 20 Hz with actual cadence limited by physics and rendering. Any missing completion, role, token, generation, binding, phase or measured time coverage fails verification. A pass means the evidence is structurally usable and the underlying cargo route passed. There is no numerical pose acceptance threshold.

`host.pose.json` and `guest.pose.json` contain the actual samples. Each pair is a coroutine observation after WaitForFixedUpdate followed by WaitForEndOfFrame. Physics continues throughout. The diagnostic does not force transforms, reset centers, advance replication or clear interpolation buffers. The capture holds the gameplay state constant. Motion of the large articulation and differences between frames remain possible. Inspect drift and spacing before treating a phase as at rest.

## Clocks in seconds

| Field | Clock and meaning |
| --- | --- |
| realtime, local, fixedTime, frame | Local Unity realtime, Mirror NetworkTime.localTime (Unity unscaled time), Unity scaled physics clock and frame counter. Local clocks are process-specific. |
| timeline | NetworkTime.time. Host uses its own local time. Guest uses Mirror's interpolated server timeline, already delayed by the client buffer. |
| buffer, lastBatch | Client interpolation buffer duration and latest connection remote timestamp on guest. The latter can belong to unrelated traffic. Host lastBatch is unused. |
| snapshots | Current reliable root buffer. adjusted is the actual buffered remote key, arrival is snapshot localTime on the receiving process. inferredSource subtracts the observed adjustment and offset from that key. Mirror can rewrite history with synthetic entries, so neither inferred source nor arrival proves a particular packet was sent. |
| adjustment, offset | Mirror send interval × (send multiplier − 1), and optional send interval × multiplier. Stored separately. |
| generation, boneTimes, playback | Current ragdoll generation, retained server pose timestamps and guest playback cursor. The guest can hold the latest skeletal sample while the timeline advances. Host receive history is unused. |

The verifier separates fixed and render rows. It brackets each guest observation with two measured host rows in the same phase and uses the nearer real host sample. `measured` matches at guest timeline. `nominalRoot` subtracts adjustment and offset for a sensitivity comparison only. Neither implies exact packet alignment. Missing adjusted brackets are counted without extrapolation. Check maxBracket, maxAbsSkew and heldBoneSamples. In a held interval a recent clock does not imply recent root or limb transmission.

## Reading the differences

Vectors and distances use world metres unless named local. All cross-peer differences are guest minus host. For each peer let P be Rigidbody.position, R its rotation, C the local centerOfMass, and W worldCenterOfMass. Use the measured Rigidbody pose independently of transform.position. The signed output includes the following.

- `predictedIfGuestZero` = ΔP − Rhost × Chost, with × denoting rotation.
- `zeroResidual` = ΔW − predictedIfGuestZero.
- `fullResidual` = ΔW − (ΔP + Rguest × Cguest − Rhost × Chost).
- `meanSigned` reports each component's mean. `maxNorm` guards against cancellation across rows. Per-peer reconstruction error checks W against P + R × C. Check actual local vectors, autoCom, scale, rootVsRB and rootVsRBDeg before interpreting the residuals. A small residual alone cannot identify the cause.

The bed reference is the first small slot transformed to world coordinates. It is a reference only for the large tow. Source, rigid and render arrays share the 14 articulated part indices. Render positions come from the active fallen mesh's bound bone copies at indices 1–14. Index 0 of the renderer is the network root. The sidecar records pivots, not skinned surface vertices. Compare each peer's sourceVsRender and sourceVsRigid against the independent cross-peer maxima.

Collider paths identify the actual hierarchy. Owner −1 means no attached rigidbody, 0 the cargo root and 1–14 the articulated indices. The controller is retained even when disabled. Compare transformed authored centers separately from measured bounds centers and extents. Disabled shapes can have empty bounds. The summary excludes inactive or disabled pairs from bounds distance and reports flag differences separately.
