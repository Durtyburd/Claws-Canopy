# West drag control comparison

Run a graphical Windows development player with `-csdev -cs-west-drag-check` alone. The fixture starts a slotless solo host with network listening disabled. WestDragChecks/result.txt grades capture completion. Check outcomes.csv separately. Use `python -B Tools/Art/WestDrag/verify.py "<WestDragChecks timestamp directory>"` to verify recorded placement, fixed ticks, callback totals and gate restoration. No production movement or release constants are overridden.

## CrewPreview 20261214-105321-657-UTC

All six pulls reached torso center X ≥ −53 within 350 fixed steps. They also passed release, reacquisition and stale input release. No blocked ticks or post-input ray obstructions were recorded. The maximum observed separation was 3.643 m, below the existing 5.5 m limit.

| Starting yaw to +X | Control seconds | West seconds | Control / west peak separation m | Paired COM difference before grip mm |
|---|---:|---:|---:|---:|
| 0° | 4.96 | 5.04 | 3.392 / 3.494 | 0.202 |
| +90° | 5.04 | 4.98 | 3.504 / 3.423 | 0.485 |
| −90° | 4.90 | 5.14 | 3.339 / 3.643 | 1.010 |

A real Raptor died at idle phase .0600 on the reference pad. All 15 bodies slept by step 395. Each fresh Raptor died at the same phase and spent one physics step consuming the initial death impulse. Its single lane placement used the saved sleeping positions and rotations, aligned by projected Tail5-to-head direction. Paired poses matched exactly at recorded precision at placement. The common COM target was (−58, .72, 38), with player at (−56.3, .2, 38). The drop delay used 23 × 20 ms, the first fixed boundary at or after .45 s. Before grip the largest paired part differences were 8.85 mm and 3.60°. No pose corrections occurred during pulling.

The control uses the identical road, with only the two named gate MeshColliders temporarily disabled. The three restorations passed and the road remained active. Other obstacles remained present. The reference body and controls demonstrate reproducibility for this initial pose only.

## Actual contact evidence

The upper cross-log was the only gate log with recorded callbacks. The table excludes exit events. Sum of impulse magnitudes counts the collision total once per callback. It is neither net directional impulse nor peak force.

| West yaw | Part | Enter/stay events | Nonzero impulses | First–last nonzero tick | Sum N·s |
|---|---|---:|---:|---|---:|
| 0° | Tail5_M | 30 | 10 | 127–136 | 8.64 |
| +90° | Tail5_M | 3 | 0 | none | 0 |
| −90° | Tail3_M | 16 | 3 | 134–136 | 4.87 |
| −90° | Tail5_M | 71 | 54 | 142–242 | 29.24 |

At −90°, Tail5's minimum reported contact separation reached −21.9 mm. Over every 0.4 s window the torso still advanced at least 0.213 m along X. At +90°, Hip_R contacted Cut Timber B during ticks 2–16 in both runs, with 6.64 N·s in the control and 3.57 N·s at west. This prop is independent of the gate. At tick 120, before any gate contact, the paired torso X differences were already 29.5, 10.0 and 58.2 mm respectively. Treat timings as individual observations. The data cannot assign the entire delay to log contact or explain the earlier uncontrolled drops.

## Repeat and shutdown

The hidden 105321-657 player wrote its results but required a window close request to finish. The fixture now keeps background updates enabled through terminal quit. The 105543-513 repeat exited on its own with code 0, matching all six pull counts, peak separations, and post-goal checks. Both runs used the same idle pose. This tests repeatability, not additional death poses.

## Reading the files

* setup.txt records idle phase, settling, placement deltas and restored colliders. parts.csv contains world poses, velocities and deviations from the initial yawed reference. Stop-stage errors include intended translation.
* ticks.csv stores post-physics COM and player displacements, drag state, active bounds and collision sums. Applied impulse is the pre-solve sum of accumulated external forces times 20 ms. The independent ray samples the horizontal path after player input. It does not expose the internal production hit buffer.
* contacts.csv names the receiving body and obstacle, preserves individual contact points and stores the callback impulse only on the first row of each event. Positive separation with zero impulse can occur without physical resistance.
* A false reacquire or timeout field after a missed goal indicates the post-goal branch did not run. This capture tested manual grip on one idle collapse. Different death animations, roll sides, random forest interactions, network observers and visible skin clipping remain untested.
