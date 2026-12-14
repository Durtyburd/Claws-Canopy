# Small dinosaur foot trial

Run from the repository root with Python 3.10 or later. No packages required.

```text
python -B Tools/Art/FootTrial/compare.py
python -B Tools/Art/FootTrial/compare.py Builds/CrewPreview/GaitChecks/<capture-directory> --keep
```

Without a capture, the script isolates the current PoseLeap world-X offsets on the derivative bind meshes at phases 0.25, 0.45, 0.50 and 0.75. The underlying clip is absent. Ankle and knee variants therefore receive identical distal rotations in this diagnostic. Use actual captured matrices to compare their articulation.

With a capture, supply one complete directory from the Windows development gait fixture. The script replays each recorded pose against unchanged source geometry and three alternative weight sets. A mismatched slot order, vertex count or maximum reconstruction error of 1 mm or more stops the comparison. No Unity installation or running player is needed for offline analysis.

## Scope and reversal

All outputs are new files under a private directory beside the script. Without `--keep` the trial is temporary. With it, each `.trial` is a Unity YAML copy for offline analysis only. Its matching `.inverse.json` stores the original changed rows and source and trial SHA-256 hashes. Calling `restore(trial_bytes, json.loads(inverse_text))` returns the original bytes without writing them anywhere. The script verifies this round trip, normalized weights, seam consistency, untouched vertices, UVs, topology and positions. There is no apply option.

The test labels the two ground-connected components below 16% of fitted length by mean X. Exact duplicate coordinates share a label. The Ankle and Knee controls use that same-side bone for the distal 4%. Higher vertices blend through the knee and back to their original influences between 6.5% and 16% of length, retaining four normalized slots. The rigid distal assignment trades toe flex for coherent motion. It cannot correct a misplaced joint pivot.

Blend uses the animated pelvis (Root_M) to damp motion from the distant ankle pivot. The left foot starts with 30% pelvis influence. The Compy right foot blends 30% ankle and 70% knee before the pelvis taper. Both sides transition back to the original upper leg weights by 16% of length. These settings were fitted to the samples below and need independent playback validation.

## Captured replay | 20261214-041244-128-UTC

Input directory `Builds/CrewPreview/GaitChecks/20261214-041244-128-UTC`. Maximum reconstruction error across ten files was 0.0000071 m. The retained review directory is `Tools/Art/FootTrial/trial-ku6fmc0a`. Both Blend copies passed byte-exact reversal. All 873 Raptor and 834 Compy changed rows are inside the selected components.

Each variant column counts faces with an eligible edge beyond 3×. The final column gives peak ratios before and after Blend. Each Raptor sample compares 1,158 faces and each Compy sample 1,114.

| Species and pose | Original | Ankle | Knee | Blend | Peak original → Blend |
| --- | ---: | ---: | ---: | ---: | ---: |
| Raptor Idle | 0 | 0 | 0 | 0 | 1.12 → 1.03 |
| Raptor Walk | 56 | 110 | 2 | 0 | 6.69 → 2.13 |
| Raptor Run | 163 | 115 | 35 | 0 | 21.34 → 2.90 |
| Raptor Leap | 150 | 41 | 0 | 0 | 16.35 → 2.21 |
| Raptor Attack | 99 | 129 | 17 | 0 | 8.69 → 2.38 |
| Compy Idle | 0 | 0 | 0 | 0 | 1.11 → 1.02 |
| Compy Walk | 157 | 0 | 0 | 0 | 14.12 → 2.21 |
| Compy Run | 202 | 51 | 4 | 0 | 22.78 → 2.67 |
| Compy Leap | 160 | 29 | 29 | 0 | 19.70 → 2.30 |
| Compy Attack | 128 | 0 | 0 | 0 | 14.76 → 2.01 |

**Review Blend first in isolation.** No eligible edge fell below one third in the ten Blend samples. Raptor Run left-foot Z span fell from 1.1625 to 0.4030 m. Compy Run right-foot span fell from 0.3125 to 0.0964 m. Compare against idle spans of 0.3996 and 0.0921 m respectively. No runtime or asset changes are implied.

Limits remain. A separate triangle area check (half cross-product magnitude, bind area above 0.000001 m²) found Raptor Walk face 290 at 10.34% of bind area and Compy Leap face 395 at 18.69%. Raptor Walk distal minima were +0.0834 and +0.1478 m relative to the actor root, improved from +0.2280 and +0.1478 m but still both elevated. Compy Walk right reached −0.0145 m. These are root-relative positions, not terrain distances. Check for sliding, loss of toe curl, ankle folds and ground gaps in consecutive frames through stance and landing, including unseen phases. Test death handoff separately. No visual acceptance from this replay alone.

## Independent sweep | 20261214-042502-115-UTC

The graphical Windows development player accepts `-csdev -cs-gait-check -cs-foot-sweep` separately from other modes. Without the last flag, the ordinary gait check is unchanged. The sweep uses an isolated host, controller travel on a flat collider and one settled cycle per gait at 20 ms intervals. The production leap runs through the first grounded frame after leap mode and ten recovery frames. PASS covers capture completeness. It does not certify the proposed skin.

Run from the Unity project directory with `python -B Tools/Art/FootTrial/sweep.py Builds/CrewPreview/GaitChecks/20261214-042502-115-UTC`. The script verifies both frozen trial hashes and restores their original bytes in memory against current assets. It never generates weights. The retained report is `sweep-u02titnb/comparison.csv`. Each replay creates a separate report directory.

Each sweep.csv row references a numbered CFT1 file, frame, simulation seconds, normalized state time, leap progress, controller grounded flag, support ray hit Y, actor origin Y, origin above support, controller bounds minimum Y and actor local-to-world matrix (three rows). The comparison adds paired geometry measurements, signed distal minima in actor coordinates and world metres above support, and maximum renderer-local reconstruction error. Negative gaps indicate penetration. Root height alone does not describe contact.

212 poses replayed with maximum reconstruction error under 0.008 mm. The summary excludes phases within 0.001 of the fitted walk/run cycle or leap progress, dropping one leap frame per animal. Landing and recovery are separate phases. The 210 retained poses cover the same rigs and clips, so this tests timing generalization only.

| Species | Motion | Frames | Peak original → Blend | Blend frames >3× | Blend frames <⅓ | Lowest distal point above pad, Blend cm |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Raptor | Walk | 45 | 14.04 → 2.80 | 0 | 19 | −13.24 to +16.34 |
| Raptor | Run | 29 | 21.30 → 3.35 | 6 | 19 | −15.20 to +29.43 |
| Raptor | Leap | 29 | 24.45 → 2.86 | 0 | 7 | +6.07 to +87.88 |
| Raptor | Landing | 1 | 2.14 → 1.12 | 0 | 0 | +9.74 |
| Raptor | Recovery | 10 | 7.26 → 1.85 | 0 | 0 | +8.49 to +9.76 |
| Compy | Walk | 42 | 14.30 → 2.21 | 0 | 20 | −2.32 to +6.96 |
| Compy | Run | 22 | 24.45 → 2.85 | 0 | 11 | −0.75 to +8.70 |
| Compy | Leap | 21 | 22.09 → 2.58 | 0 | 13 | +4.53 to +47.24 |
| Compy | Landing | 1 | 5.71 → 1.55 | 0 | 0 | +1.01 |
| Compy | Recovery | 10 | 7.16 → 1.71 | 0 | 0 | +0.68 to +2.10 |

**Hold both Blend copies.** Raptor Run frame 365, face 4031, left edge 3797–3799 shrinks from 48.736 to 0.528 mm between ankle and pelvis weights. Frame 353 penetrates 15.20 cm, while both distal regions clear 5 cm in 40 of 45 Walk frames. Grounded origin offset is +8 cm. Compy Leap frame 606, face 451, right edge 349–338 shrinks from 32.630 to 1.163 mm. Vertex 338 still carries three tail influences. Compy Run frame 520, face 450, edge 348–349 shrinks from 16.947 to 1.612 mm across the knee/ankle/pelvis blend. Grounded origin offset is +1.5 cm. Review joint pivots, transition weights and support offsets separately. No direct assessment of lateral slip or visual acceptance from these extrema.

## Capture format

`GaitCheck.cs` writes `{Raptor,Compsognathus}-{Idle,Walk,Run,Attack,Leap}.foot` beside each corresponding PNG at the same rendered frame. The schema is little-endian.

1. Four ASCII bytes `CFT1`, signed 32-bit Unity frame, float32 normalized animator time, float32 LeapPhase (−1 outside leap), int32 bone count, int32 vertex count.
2. Actor world-to-local times renderer local-to-world, as the first three rows of a 4×4 affine matrix, 12 float32 values in row order.
3. One record per skin slot in order. BinaryWriter UTF-8 name with a 7-bit encoded byte length (the reader accepts the current short names only), then the same 3×4 layout for renderer world-to-local times live bone local-to-world times mesh bind pose.
4. Renderer-local XYZ float32 triples from BakeMesh(false) in vertex order. No trailing data.

## Measurements

Compare the same zero-based faces touching either labelled component for each variant. Ratios use bind edges at least 1 mm long. Counts include a face once if any eligible edge exceeds 3× or falls below one third. Growth includes every edge. Each retained pose CSV gives per-face results. Root-relative minimum height and longitudinal span cover only the distal region. They help flag an excessively long lever or floor risk but cannot establish planted contact, sliding or toe clearance over a complete stride.
