# West drag control comparison

## Optional clear start

Run `-csdev -cs-west-drag-check -cs-west-drag-clear` for six idle pulls. Append `-cs-west-drag-attack` for the separate ten-pull attack matrix. Omitting the clear flag retains the original 5 m test.

The clear flag moves torso and player 1.10 m along +X to (−56.90, .72, 38) and (−55.20, .20, 38). The horizontal offset remains 1.70 m. Travel to X −53 drops to 3.90 m. The player begins between the logs. Compare within each pair since the approach distance differs from the original test.

Read the pair lines in setup.txt separately from capture PASS and outcomes.csv. A single unintended contact in either arm makes both ineligible for the clear comparison. All pulls still run. clearance.csv records each probe and each contamination by trial, phase, tick, subject, kind and object. The 39 probes per trial cover the 15 cargo shapes at placement and the player capsule at placement and after all 23 settling steps. Queries use solid colliders. Cargo callbacks during settling count even at zero impulse. Road support, self contacts and exits from the reference pad are exempt. Pull contacts remain in contacts.csv and do not disqualify the start. The verifier cross-checks probe coverage, callback identities and pair labels. Clearance applies to these physical samples only. It does not certify skin clearance or continuous motion between steps.

## Clear captures 20261214-111238-168-UTC and 20261214-111247-596-UTC

All three idle and five attack pairs qualified. The verifier checked 624 probes, all 23 settling steps per trial and the recorded collision callbacks. No contamination occurred. Cut Timber B was absent from both contact files. All 16 pulls reached X ≥ −53 and passed release, reacquisition and stale release. No blocked ticks or path hits were recorded. One pull still showed a transient snag.

| Death and yaw | Control / west seconds | West delay s | Peak separation control / west m | West Tail5 log | Nonzero / total enter and stay | Sum N·s | Min contact separation mm |
|---|---|---:|---|---|---:|---:|---:|
| Idle 0° | 3.86 / 3.94 | 0.08 | 3.018 / 3.110 | Upper | 37 / 58 | 13.983 | −0.67 |
| Idle +90° | 3.64 / 3.92 | 0.28 | 2.970 / 3.318 | Upper | 53 / 86 | 36.458 | −3.29 |
| Idle −90° | 3.80 / 3.90 | 0.10 | 2.952 / 3.051 | Lower | 3 / 5 | 11.485 | +0.83 |
| Attack 0° | 3.64 / 3.74 | 0.10 | 2.817 / 2.848 | Upper | 53 / 86 | 31.115 | −5.70 |
| Attack +90° | 3.58 / 3.78 | 0.20 | 2.959 / 3.166 | Upper | 35 / 53 | 21.267 | −1.06 |
| Attack −90° | 3.80 / 4.06 | 0.26 | 3.014 / 3.294 | Upper | 47 / 76 | 14.210 | −9.50 |
| Attack +45° | 4.24 / 4.72 | 0.48 | 3.521 / 4.199 | Upper | 146 / 156 | 804.418 | −96.78 |
| Attack −45° | 3.72 / 3.74 | 0.02 | 2.829 / 2.849 | Lower | 3 / 8 | 9.603 | +1.38 |

The final four columns describe Tail5 only. Impulses are summed magnitudes counted once per callback. Minimum separation uses all reported contact points for that limb. Idle −90° also reported five upper-log head callbacks with zero impulse.

### Attack west +45° deserves visual review

Tail5 recorded nonzero impulses from pull tick 63 through 212 with gaps. The torso moved backward 22.1 mm between ticks 126 and 146 (2.52–2.92 s), while the open control gained at least 256 mm over every 0.4 s window. Tail5 peaked at 41.02 N·s in one callback at tick 141. Its deepest reported separation occurred at tick 146 near (−55.494, .297, 39.277). The torso recovered to X −53.501 at tick 212 and reached the goal at tick 236 with peak player separation 4.199 m, below the 5.5 m limit.

Other upper-log impulses in this pull involved the left hip (73.917 N·s), left knee (17.497), Tail3 (10.810) and right hip (5.077). Both ankles and the right knee reported zero impulse. Before grip, the paired torso centers differed by .499 mm and the largest part differences were 5.845 mm and 1.923°. The earlier 5 m attack +45° pull had timber contact during settling and only 33.154 N·s on Tail5 at the gate. The changed start and shorter approach prevent attributing this difference solely to timber removal. These samples establish a physics transient. They cannot quantify visible skin distortion or establish repeatability across independent falls.

## Optional attack death

Add `-cs-west-drag-attack` to `-csdev -cs-west-drag-check` to run ten trials. The fixture uses PlayAttack after 25 idle warmup frames. Every Raptor must reach the stable Velociraptor_New_Attack clip at normalized .1152 within .0001 before actual damage. The earlier 080051-512 handoff measured .1151999. No clip time is forced during the strike. One 15-part sleeping reference is shared by all trials. An open and a gated trial run at each of 0°, +90°, −90°, +45° and −45°, in that order. Yaw changes the starting body orientation. The player continues along +X.

The output root and limits stay the same. The verifier infers the matrix from the recorded reference death and checks every death phase and restoration. Failure to reach a goal is a measured outcome. The remaining distance is max(0, −53 − final COM X) metres. A failed acquisition has no drag ticks. An unattempted reacquisition or stale release after a missed goal is not an independent failure.

Run a graphical Windows development player with `-csdev -cs-west-drag-check` alone. The fixture starts a slotless solo host with network listening disabled. WestDragChecks/result.txt grades capture completion. Check outcomes.csv separately. Use `python -B Tools/Art/WestDrag/verify.py "<WestDragChecks timestamp directory>"` to verify recorded placement, fixed ticks, callback totals and gate restoration. No production movement or release constants are overridden.

## Attack capture 20261214-110422-637-UTC

The verifier confirmed all ten pulls reached torso center X ≥ −53 within seven seconds, with zero remaining distance. All ten passed release, reacquisition and stale input release. No blocked ticks or post-input path hits occurred. The largest separation was 3.796 m against the 5.5 m limit. The smallest forward gain over any rolling 20-step interval was 174 mm at west −90°.

| Body yaw | Control / west seconds | Control / west peak separation m | Before grip paired torso / largest part difference mm | Largest paired angle difference before grip |
|---|---|---|---|---|
| 0° | 4.58 / 4.84 | 2.888 / 3.281 | 0.330 / 5.243 | 1.628° |
| +90° | 5.20 / 5.10 | 3.796 / 3.614 | 2.556 / 18.876 | 11.923° |
| −90° | 4.80 / 5.14 | 3.280 / 3.648 | 1.304 / 5.743 | 2.525° |
| +45° | 4.88 / 4.72 | 3.295 / 3.087 | 3.764 / 11.306 | 6.904° |
| −45° | 4.96 / 4.78 | 3.386 / 3.161 | 1.299 / 9.945 | 5.135° |

All 11 deaths recorded normalized phase .1151999. The reference slept at step 240 with all 15 bodies asleep. Each fresh death consumed one physics step before placement using that single reference. Paired positions matched within .002 mm at placement and rotations matched at recorded precision. The 23 settling steps produced the differences above. All five controls restored both gate colliders and verified the road.

Only the upper cross-log produced nonzero gate impulses. Each sum counts the magnitude once per callback. Tick ranges span the first and last nonzero event and can include gaps. Minimum separation uses all reported pull contact points for that limb and log.

| West yaw | Limb | Nonzero / enter and stay callbacks | Tick range | Sum N·s | Minimum separation mm |
|---|---|---:|---|---:|---:|
| 0° | Tail3_M | 16 / 27 | 114–130 | 11.678 | +0.09 |
| 0° | Tail5_M | 26 / 41 | 129–154 | 37.471 | −17.94 |
| +90° | Tail5_M | 31 / 37 | 128–158 | 26.621 | −5.33 |
| −90° | Tail3_M | 16 / 24 | 132–148 | 37.392 | −3.70 |
| −90° | Tail5_M | 45 / 77 | 182–244 | 11.449 | −1.39 |
| +45° | Tail5_M | 76 / 91 | 143–228 | 33.154 | −5.42 |

Lower-log contacts had zero reported impulse throughout. At +90° the head and two neck bodies recorded 42 callbacks combined. At +45° the right ankle recorded five. At −45° neither gate log registered contact, even though the gated pull finished .18 s earlier.

Cut Timber B remained active in both lanes. During settling, right knee separation from that prop reached −136.97 mm at +45° and Tail3 separation reached −80.05 mm at −45°. Timber impulses continued through pull ticks 9 and 17 respectively. At +90° the left hip also contacted the timber during settling. These starting contacts and pre-grip divergence limit causal comparisons. All pulls followed +X with one shared attack collapse. The goal measures torso progress only. It cannot establish full tail clearance, visible skin integrity, or results for diagonal player routes.

## Idle capture 20261214-105321-657-UTC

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

* setup.txt records the death phase, settling, placement deltas and restored colliders. parts.csv contains world poses, velocities and deviations from the initial yawed reference. Stop-stage errors include intended translation.
* ticks.csv stores post-physics COM and player displacements, drag state, active bounds and collision sums. Applied impulse is the pre-solve sum of accumulated external forces times 20 ms. The independent ray samples the horizontal path after player input. It does not expose the internal production hit buffer.
* contacts.csv names the receiving body and obstacle, preserves individual contact points and stores the callback impulse only on the first row of each event. Positive separation with zero impulse can occur without physical resistance.
* A false reacquire or timeout field after a missed goal indicates the post-goal branch did not run. These captures tested manual grip on one idle and one attack collapse. Other roll sides, random forest interactions, network observers and visible skin clipping remain untested.
