# Animation handoff · December 13

- Added .codex/agents/creature-rigging-animation.toml and documented mandatory animal and player physics. PrototypeDinosaurVisual and WildlifeMealPose drive stationary sips, grazing and pulls, with 0.3 s release. Before the ownership split I also wired Wildlife, PrototypeHuntTarget and WildlifeCheck, updated project notes and ran the Windows host check. Those shared files and further packaging now belong to lead.
- Windows host passed at 22:37 UTC for pose sampling, six animal falls, 11-body crew fall and reset. [Crew fall on the forest road](../updates/2026-12-13_22-37-07_UTC_wildlife-crew-fall.png) shows a grounded body with closely overlapping legs and tucked arms. Review knee and elbow bend direction under different impacts. CrewRagdoll uses symmetric swing limits and ignores all internal collisions.
- After that build, shifted the bend from Neck0 to the Neck1 joint to avoid displacing anchors by up to 0.351 m. Added repeated sample and disable cleanup. Unity isolated test using the revised helper on prefab copies, 180 frames at 60 Hz for each of 18 combinations, found zero jaw drift after release, unchanged root poses and maximum joint anchor gap below 0.002 mm across 84 links. This uses the prefab pose and a test activity enum. It does not simulate falls or actual Animator clips.
- Lead should package the pivot fix and check interrupted meals during dynamic falls, remote playback and foot and muzzle contact. Meal conveys activity only. Exact contact needs an agreed point on the water, plants or carcass. Living active ragdoll reactions remain open.

## Directional fall and turn pass

Seth requests that the animation specialist always share findings, changes and verification gaps with the lead. Send the lead a direct update at each checkpoint and keep this handoff current.

Run **Tools → Claw Canopy → Audit rig motion** in Edit Mode. RigMotionAudit.cs is an editor-only diagnostic under Assets/Scripts/Prototype so it can exercise the internal runtime helpers. It instantiates the player and creature prefabs inside a temporary preview physics scene. Compare RigAudit lines in the Editor log. The revised preview left SampleScene clean before and after.

- CrewRagdoll.cs derives the bend plane from the starting pose and reverses the CharacterJoint axis to allow flexion. Four impacts at 3 m/s over two seconds each originally measured peak backward knee and elbow angles of 101.43° and 69.72°. The corrected axis reduced these to 15.25° and 26.33° with all four resets and maximum anchor separation 3.5 cm. Earlier 22:51 UTC build had the incorrect sign.
- Interrupted small and large poses at 0.95 s in each of drink, graze and feed. Jaw displacement in the first 20 ms matched rest at 3.9 mm. Peak anchor separation reached 8 cm over 1.5 s, also seen at rest. No additional first-step snap reproduced. This exercises hull physics from a sampled pose without networking or a live Animator update.
- PrototypeDinosaurVisual.cs, WildlifeTurnPose.cs and WildlifeMealPose.cs layer delayed yaw around the Head_M and Tail1_M pivots. All six rigs reached 4.4° and 8° at 120°/s through yaw wrap, with clean restoration and no root displacement. Inspector turn lag ranges from 0 to 15 degrees. Meals including blend-out, attacks, teleports and death suppress turn offsets. This is cosmetic follow-through. Live collision-driven reactions and multiplayer review remain open.

Final preview after tighter solver settings on four distal links only, December 13. Peak projected reverse angles in degrees across the two-second simulations follow.

| Impact | Knee | Elbow | Maximum reverse bend in final 200 ms |
|---|---:|---:|---:|
| Forward | 0.41 | 13.23 | 0.16 |
| Backward | 1.98 | 18.08 | 0.35 |
| Left | 5.10 | 19.37 | 0.59 |
| Right | 0.77 | 26.96 | 0.05 |

All four 11-body resets succeeded. Peak separation was 3.5 cm. The residual right-impact elbow excursion is transient and needs visual review. The final audit repeated the meal and turn results with SampleScene clean before and after. Lead owns packaged verification. The final solver change compiled after the 22:54 UTC forest build.

## Packaged directional comparison plan • awaiting lead scheduling

The lead confirmed the latest solver in RecoveryPrototype, built 22:58:13 UTC. At planning time WildlifePreview was dated 22:51:13 UTC. The wildlife-test profile targets WildlifePreview. Current WildlifeCheck uses one diagonal impulse (1, 0, 2) and frames the player after 1.55 seconds. That still cannot establish whether the transient is visible.

1. Lead to schedule a development-only directional capture in a fresh package and record the build stamp and revision. Keep the existing diagonal check as a control. Use one fresh host setup per direction, with matched spawn, facing, lighting, idle phase and flat ground. Match RigMotionAudit with world forward, back, left and right impacts at 3 m/s.
2. Capture the full body from before impact through two seconds, then confirm the 11-body reset. Record a side view and a three-quarter view that exposes the affected arm. Save timestamped frames with the physics-step index, signed bend per limb and anchor separation. Check for skipped physics steps before drawing conclusions.
3. Review at normal speed first, then inspect frames around peak extension and the final 200 ms. Compare left versus right for visible backward folding, arm clipping, snapping and persistent distortion. Record the clearest frame sequence, actual playback timing and reset outcome for each direction. Repeat visible anomalies from the same start.
4. Send evidence to lead before proposing limits or changing the solver. Leave surface contact pending host-point and network-cost review. No directional packaged captures have been claimed by this plan.

## Windows directional helper • ready for lead packaging

CrewFallCaptureCheck.cs and its .meta are isolated in Assets/Scripts/Prototype. Windows development players only. Launch one graphical process at a time on port 17984, 1280×720 window, 120 s launcher deadline. Example arguments follow.

```
-csdev -cs-fall-check -cs-fall-direction right -cs-fall-view side
```

Use each combination of right, left, forward, back, control with side and quarter. Values and flags are case sensitive. The four cardinal velocities are ±X and ±Z at 3 m/s. Control uses (1, 0, 2) m/s. No other -cs flags may accompany this mode. Mixed checks decline capture. Invalid selectors or duplicates on an explicit fall launch exit 2 before using paths. Use a fresh process per combination. The 110 s internal timeout leaves launcher margin.

Under FallChecks/<direction>/<view>/ beside the executable, expect these files.

- result.txt starts RUNNING with a UTC timestamp. Await a fresh PASS and exit 0 or FAIL and exit 1. Includes frame count, max_gap_m, reset_verified and per-limb peak reverse degrees, peak step and settled maximum reverse degrees. Treat timeout, stale output and missing terminal status as failures. Do not review old frames from an incomplete run.
- frame_0000.jpg through frame_0100.jpg are 960×540 at JPEG quality 90, at most 1 MiB each. The separate camera follows the pelvis from +X or an elevated +X, -Z angle with its own light. This is an inspection view. Numbered paths are reused. Frame zero is the pose after impact before the first physics integration. Play at 50 fps for normal simulation speed. The process temporarily sets captureDeltaTime to 0.02 s and restores it before reset and on cleanup.
- samples.csv has 101 data rows. Columns are filename, simulation_time_s, physics_step, unity_frame, left_elbow_deg, right_elbow_deg, left_knee_deg, right_knee_deg, max_gap_m, peak_reverse_deg and settled_reverse_deg. Times are relative to handoff. Positive bends mean flexion. Negative bends mean extension past straight in the initial projected bend plane. The final two columns are running maxima of reverse magnitude across all four limbs, with settled starting at step 90 (1.8 s). Success requires uninterrupted steps through 2 s, rendered frames, active 11-body fall, the existing gap and pelvis bounds, return to ship alive, enabled controller and animator, and all eleven bodies inactive and kinematic.

Read-only Roslyn check against the Windows development response file passed with 250 references and 86 sources. Exclusion checks passed for editor, non-Windows and non-development configurations. No package, runtime capture or visual acceptance performed by animation. Lead to verify the first process output before collecting the remaining views.
