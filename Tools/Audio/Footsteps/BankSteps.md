# Riverbank and bed footstep review

**The current mapping leaves part of the dry bank silent.** Neither sloping bank nor the bed selects a local step clip. On both recorded routes, the first mapped terrain was above water. The capture ran before night with the local step gate closed. It provides movement and support evidence only.

## Measured south bank route

The [egress verifier](../../Ecosystem/bank_egress.py) passed on 14 December 2026. From the repository root run

```powershell
python -B Tools/Ecosystem/bank_egress.py Builds/CrewPreview/BankEgressChecks/20261214-115853-268-UTC
```

Each walk tick below is approximately 20 ms. Both walks were upright, grounded throughout and free of side contacts. Water plane Y is −0.62 m. The feet and their support point cross it at different times.

| Measured quantity | Direct | Southwest |
|---|---:|---:|
| Walk ticks and total XZ travel | 113, 9.040 m | 134, 10.720 m |
| First feet above water | 28 | 43 |
| First support above water | 31 | 48 |
| South sloping riverbank support | 1–59 | 1–85 |
| Travel through last bank sample | 4.720 m | 6.800 m |
| Above-water bank support ticks | 31–59 | 48–85 |
| XZ from first above-water bank point to last bank point | 2.240 m | 2.960 m |
| South shaped forest terrain support | 60–113 | 86–134 |
| XZ from first terrain point to final walk point | 4.240 m | 3.840 m |

Distances sum successive horizontal feet displacements. The bank-to-terrain transition spans one additional 0.080 m interval per walk. Minimum recorded walking normal Y exceeded 0.929 and the largest feet-to-support height difference was below 0.103 m. Both fit the audio probe's slope and vertical reach. [BankEgressCheck](../../../Assets/Scripts/Prototype/BankEgressCheck.cs) uses a 12 m all-layer ray from 0.35 m above the feet. [SampleSteps](../../../Assets/Scripts/Prototype/PrototypePlayer.cs) uses a 0.56 m default-layer interaction ray from 0.32 m above the feet, excluding triggers and self, and requires normal Y above 0.55. The survey cannot prove identical first hits at render time.

The bank cameras recorded immersion 0, 1 and 0 during stationary standing, crouching and standing again. The separate bed trial recorded immersion 1 for all three poses and River bed support through all 100 post-exit pose ticks. It contained no walk. Camera immersion during the walking frames was not logged. The [egress review](../../Ecosystem/BankEgress.md) also records persistent truck wheel overlap in the bed comparison.

## Inference for active-night travel

- [ForestRiverBanks](../../../Assets/Scripts/Prototype/ForestRiverBanks.cs) names the two mesh colliders South sloping riverbank and North sloping riverbank. [FootstepCadence.Surface](../../../Assets/Scripts/Prototype/FootstepCadence.cs) maps neither name nor River bed. Unknown support clears partial phase. This applies even on the measured above-water bank stretches, each longer than one 1.92 m walk interval. The north side is a source finding only.
- South shaped forest terrain maps to leaves. The first valid sample anchors position, so bank travel cannot contribute to the first leaf contact. The lowest measured mapped support was Y −0.050 m on both walks, 0.570 m above the water plane.
- As a timing sensitivity check, sample the saved walk and hold positions every two or three physics ticks at nominal 40 or 60 ms, testing every starting offset. Use the final support path component as collider name, reset on unknown, anchor on first mapped sample and accumulate accepted XZ travel divided by 1.92 m using the current cadence thresholds. Across these five offline alignments the direct route projects two starts, first at walk tick 86–89. Southwest projects one or two, first at 110–112. The second southwest start depends on retaining almost the entire mapped stretch. These are illustrative counts. The actual LateUpdate schedule and audio rays were not recorded.
- [LocalFootsteps](../../../Assets/Scripts/Prototype/LocalFootsteps.cs) and SampleSteps do not consult [camera immersion](../../../Assets/Scripts/Prototype/RiverNightView.cs) or water height. A mapped collider under water could therefore select a dry clip if travel and other gates passed. No such support occurred in these walks. An already playing one-shot can finish after entering unknown support because that branch resets cadence without stopping the source. Neither dry underwater starts nor lingering tails were measured.

The evidence concerns local human step requests. It does not establish AI hearing, audible output, a north-bank path, or moving bed behavior. No sound or gameplay change was made.
