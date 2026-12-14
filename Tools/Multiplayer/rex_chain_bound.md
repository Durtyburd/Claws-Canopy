# Fixed tow-point feasibility screen

**Stop before fitting.** Under the tested length and angle constraints, no rotation up to 15° can keep the entire recorded sequence within the existing 5 cm flat-deck tolerance. One witness suffices to rule out a correction at its pose. The screen finds at least one at 151 of 342 sampled poses even at 15°. It does not establish a feasible minimum beyond the tested range.

Run from the project root with Python 3.10 and NumPy.

```powershell
py -3.10 -B Tools/Multiplayer/rex_chain_bound.py Builds/CrewPreview/RexTowPoseChecks/baseline
py -3.10 -B Tools/Multiplayer/test_rex_chain_bound.py -v
```

## Evidence and limits

| Baseline | Poses | Blocked at 0° | 5° | 10° | 15° | Necessary angle lower bound | Step / vertex |
|---|---:|---:|---:|---:|---:|---:|---|
| East north | 85 | 41 | 40 | 40 | 38 | 46.345° | 630 / 424 |
| East south | 86 | 43 | 41 | 39 | 37 | 34.125° | 340 / 424 |
| West north | 89 | 45 | 43 | 41 | 39 | 35.657° | 350 / 2007 |
| West south | 82 | 44 | 42 | 40 | 37 | 46.157° | 640 / 424 |
| Total | 342 | 173 | 166 | 160 | 151 | | |

The lower bounds are rounded. They admit arbitrary axes, including yaw, independent motion per vertex, and escape through any edge. Real pitch/roll-only chain motion is more restricted. The count covers the recorded 5 Hz samples and terminal frames. Nothing is inferred about unobserved instants or a different physical simulation. A pose with no obstruction certificate can still fail.

The cargo endpoint of the cable is the root Rigidbody world center of mass in PrototypeWinch. PrototypeCorpseHull resets that mass center after enabling the hulls. The Rex prefab uses automatic center of mass. Only one symmetric Root_M capsule belongs to the root in each header. Its endpoints' midpoint and transformed center agree within 0.009 mm. The inferred anchor projects to the recorded longitudinal cargo position in tow.csv within 0.504 mm across all frames. Rotation about this midpoint leaves it invariant by construction. TOWPOSE1 did not log the independent three-dimensional center of mass so the actual full 3D anchor residual cannot be certified. The bound assumes this inferred center and unchanged root scale, lengths and weights.

## Construction

The torso includes the cargo root and both spine pivots in their recorded relative pose. All three may rotate together around the inferred tow point. The neutral mesh retains those transforms and resets all other chains to the fallen bind in their respective parent frames. The parent indices collapse unweighted helper bones. Captured parent-relative translations differ from rest by at most 0.026 mm. The largest angular excess over nominal limits is 0.019°. Uniform-scale cancellation and relative rotation orthogonality are checked. Every sampled baked vertex falls within its estimated neutral reach.

For each vertex and adjustable link, let r be the rest distance to the link pivot and w the total skin weight of that link and its descendants. Rotate ancestors before descendants. At each operation, the neutral descendant contributions and the pivot share all earlier ancestor transforms, preserving their mutual distances. The contribution can move at most 2wr sin(limit/2). Sum these chords by the triangle inequality. Use 18° for hips, knees and ankles, 14° for neck and head, 15° for tail segments. Widen each by 0.1° and pad total reach by 1 mm. The resulting independent reach ball is deliberately generous.

Let v be the vector from tow point to neutral vertex. For a plane with outward unit normal n, the greatest possible projection after a torso rotation bounded by a is |v| cos(max(0, angle(v,n) − a)). Add the independent joint reach. The vertex must be able to reach the plane 5 cm below the deck, or any of the four side planes of the flat footprint. Invert the projection for each exit and take the minimum angle per vertex, then the maximum across vertices and frames. Even these independent choices fail. There is no per-vertex correction or clamping.

A second check grants the full torso chord in every direction plus joint reach. The strongest remaining distances to the nearest exit at 15° are below. These witnesses differ from the angular maxima. All are closest to the physical root capsule. Positive hull gaps mean outside the support. Lengths are metres.

| Baseline | Step / vertex | Existing deck clearance | Hull gap | Joint reach | Remaining obstruction |
|---|---|---:|---:|---:|---:|
| East north | 670 / 420 | −0.721 | 0.739 | 0.190 | 0.175 |
| East south | 330 / 424 | −0.538 | 0.619 | 0.128 | 0.087 |
| West north | 330 / 425 | −0.565 | 0.641 | 0.071 | 0.061 |
| West south | 570 / 420 | −0.708 | 0.730 | 0.191 | 0.161 |

## Surface and continuity

Existing baked surface measurements against each fallen rest mesh are retained as controls. The largest total triangle area ratio was 1.01921, largest absolute single-triangle area growth 0.09542 m² and largest edge growth 0.42915 m. West-south had up to 61 sampled vertices inside one rail AABB. The largest change of any baked vertex after subtracting anchor translation between neighboring samples was 1.717 m. It includes real body rotation and articulation over the sample interval and cannot establish an instantaneous jump.

A rigid torso rotation of the unchanged surface preserves every edge and triangle area. The greatest recorded anchor radius was 6.309 m, yielding maximum rigid-only chord displacements of 0.550, 1.100 and 1.647 m at 5°, 10° and 15°. These are geometric limits for the original surface, not measured shifts of a fitted animation. No corrected area, depth, rail clearance, support contact or temporal behavior is claimed. The feasibility stop prevented fitting a trajectory.
