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

CrewFallCaptureCheck.cs and its .meta are isolated in Assets/Scripts/Prototype. Windows development players only. Launch one graphical process at a time with NetworkServer.listen=false (lead revision, no external port binding), 1280×720 window, 120 s launcher deadline. Example arguments follow.

```
-csdev -cs-fall-check -cs-fall-direction right -cs-fall-view side
```

Use each combination of right, left, forward, back, control with side and quarter. Values and flags are case sensitive. The four cardinal velocities are ±X and ±Z at 3 m/s. Control uses (1, 0, 2) m/s. No other -cs flags may accompany this mode. Mixed checks decline capture. Invalid selectors or duplicates on an explicit fall launch exit 2 before using paths. Use a fresh process per combination. The 110 s internal timeout leaves launcher margin.

Under FallChecks/<direction>/<view>/ beside the executable, expect these files.

- result.txt starts RUNNING with a UTC timestamp. Await a fresh PASS and exit 0 or FAIL and exit 1. Includes frame count, max_gap_m, reset_verified and per-limb peak reverse degrees, peak step and settled maximum reverse degrees. Treat timeout, stale output and missing terminal status as failures. Do not review old frames from an incomplete run.
- frame_0000.jpg through frame_0100.jpg are 960×540 at JPEG quality 90, at most 1 MiB each. The separate camera follows the pelvis from +X or an elevated +X, -Z angle with its own light. This is an inspection view. Numbered paths are reused. Frame zero is the pose after impact before the first physics integration. Play at 50 fps for normal simulation speed. The process temporarily sets captureDeltaTime to 0.02 s and restores it before reset and on cleanup.
- samples.csv has 101 data rows. Columns are filename, simulation_time_s, physics_step, unity_frame, left_elbow_deg, right_elbow_deg, left_knee_deg, right_knee_deg, max_gap_m, peak_reverse_deg and settled_reverse_deg. Times are relative to handoff. Positive bends mean flexion. Negative bends mean extension past straight in the initial projected bend plane. The final two columns are running maxima of reverse magnitude across all four limbs, with settled starting at step 90 (1.8 s). Success requires uninterrupted steps through 2 s, rendered frames, active 11-body fall, the existing gap and pelvis bounds, return to ship alive, enabled controller and animator, and all eleven bodies inactive and kinematic.

Read-only Roslyn check against the Windows development response file passed with 250 references and 86 sources. Exclusion checks passed for editor, non-Windows and non-development configurations. No package, runtime capture or visual acceptance performed by animation. Lead to verify the first process output before collecting the remaining views.

The 23:51:32 UTC right/side result passed all 101 frames and reset. Checked 960×540 JPEG decoding, contiguous physics and Unity steps and exact timestamps. The left elbow peaked at 9.14° reverse at 0.48 s, with the foreground glove cut off by the road. At that instant both knees were flexed forward 53.24° and 98.77°. Foreshortening hides leg depth. Confirm with quarter view and world-space mesh versus collider heights before attributing clipping to physics. Timed frame inspection only, no normal-speed video review.

## Dinosaur skin baseline • before lead weight repair

Tools/Claw Canopy/Audit creature skins (Assets/Editor/World/CreatureSkinAudit.cs) runs in an already open editor after compilation. SampleScene was clean before and after the audit. Each fresh preview uses the active prefab skin, samples eight phases per idle/walk/run clip, then simulates a rigidbody fall from idle on a level box for 100 steps of 20 ms. Step 1 and every fourth step are baked. This omits network, terrain and gameplay. Compare maximum posed edge length divided by rest length for edges at least 1 mm long. The counts below are triangles that exceeded 3× in at least one sample of that phase. The cutoff is for diagnosis only.

| Derivative | Locomotion count / worst ratio | Fall count / worst ratio | Worst fall triangle, vertices and dominant bones |
|---|---|---|---|
| IguanodonWorkingRig | 424 / 49.2× | 366 / 45.9× | 264, 206 Elbow_R to 207 Ankle_R |
| Parasaurolophus_meshes | 381 / 91.3× | 480 / 139.1× | 2466, 1766 Wrist_R to 1765 Ankle_R |
| RaptorWorkingRig | 353 / 59.1× | 509 / 84.9× | 4303, 4083 Rump_L to 4084 Wrist_L |
| T-Rex_meshes | 330 / 33.7× | 413 / 20.4× | 1718, 1385 Head_M to 1387 Chest_M |
| CompsognathusSkin | 443 / 102.1× | 396 / 95.2× | 3343, 2595 PinkyFinger3_L to 2593 Hip_L |
| PachycephalosaurusSkin | 318 / 22.1× | 402 / 52.1× | 197, 145 Tail7_M to 144 Ankle_L |

All six have supported editor shaders and valid albedos. The four glTF derivatives bind 4096² color textures. Compy and Pachy bind 2048² URP Lit textures. Tools/Art/creature_mesh_audit.py decodes serialized Unity mesh buffers offline. All six have normalized weights with valid active indices, UV0 within unit bounds and no collapsed UV triangles at area determinant tolerance 1e-10. The four GLB-derived UV arrays match all 17,017 source coordinates within 1e-5 after vertical conversion. Texture stretching is consistent with deformation of triangles shared across unrelated bone chains. These checks do not rule out separate player shader issues. Prior packaged ModelChecks from 17:01 UTC show visible triangular streaks, especially Parasaurolophus and Iguanodon. Lead owns derivative corrections and new packaged comparison.

## Paired carcass handoff audit

Lead invocation in idle Edit Mode, with no network session, compilation or build active. Select **Tools → Claw Canopy → Audit carcass handoff** and filter the Console or Editor.log for **CarcassAudit**. The original **Audit creature skins** menu retains the earlier direct-skin test. This new mode has undergone offline code checks only. No measured results from this mode are claimed here.

- Each species runs in a separate disposable preview physics scene with a level box at y=0. The script initializes only local preview components and the Mirror identity references. It samples idle at time zero at y=0.07 m, facing +X, then calls the real TakeDamage path. This runs PrepareArticulation, Activate and CarcassSkin. Each simulated 20 ms step calls the ragdoll LateUpdate to propagate the render pose. The preview creation destination is restored in a finally block.
- Expect eight paired measurement lines per species (four phases × two bindings), one handoff inventory line and two travel/gap lines. Compare supported (CarcassSkin) and direct (original mesh and original bones) at identical physics instants. Both use the same pre-death world-space baseline and the same prepared articulation. The difference isolates skin binding, not solver changes. A topology mismatch or missing runtime hook is an error.
- Handoff precedes integration. Settled means 90 ticks (1.8 s), not guaranteed sleep. Drag and reel use WildlifeCheck.CheckTraction force parameters and 6 m targets along +X then +Z. Each pull applies 70 steps, then five free steps before measurement. Eleven more free steps separate the drag measurement and reel. Inspect travel and maximum joint gap alongside the poses. The packaged check expects travel above 0.1 m and gap under 0.08 m. No network claims, actual truck, changing terrain or remote interpolation are tested.
- **>3x** counts triangles with an edge stretched past three times its initial length, divided by triangles with at least one initial edge of 1 mm or longer. **peak** is the worst eligible edge ratio. **growth** measures maximum absolute length increase in metres across all edges, including shorter edges. **growthPct** expresses it as a percentage of body length. The packaged test expects growth below 10%. Triangle ordinals after **t** are zero-based, with -1 for no positive maximum. **below** counts all baked vertices with negative world y, including seam duplicates. **depth** is the largest penetration in metres. These are endpoint samples, not an all-frame maximum or a visual verdict.

Offline verification used Roslyn C# 9 semantic diagnostics for CreatureSkinAudit.cs against the existing editor response file (383 references, 49 source files). No diagnostics. Runtime assembly metadata confirmed the preview initialization hooks, _skin field, PullTowards, PrepareArticulation, LateUpdate and Follow. The editor and Mirror assemblies expose the nonpublic scene routing and identity hooks used here. Recheck these hooks after a Unity or Mirror upgrade.

## Adult T. rex bridge haul | paired hull comparison

### Recorded evidence

The isolated Windows CrewPreview built at 02:29:37 UTC on 2026-12-14 hauled the 12 m adult with the real truck and winch. Each direction used a fresh local host. All four loads cleared and stopped. No rail collision callbacks or penetrating hulls were recorded. Peak joint gap was 0.01801 m. No eligible triangle exceeded 3× its initial edge length. Visual clipping still failed all four crossings.

| Crossing | Midspan vertices below deck / 4,322 | Deepest point below deck | Midspan signed vertex distance to rail box |
| --- | ---: | ---: | ---: |
| West north | 1,246 | 1.528 m | +0.324 m |
| West south | 1,298 | 1.873 m | −0.094 m |
| East north | 1,474 | 2.070 m | +3.145 m |
| East south | 1,649 | 2.489 m | +2.250 m |

Evidence lives under `Builds/CrewPreview/RexBridgeChecks/{west-north,west-south,east-north,east-south}/`. Match the run timestamp in `result.txt` before reuse. Read `tow.csv`, `middle.jpg` and `middle.bin` together. The binary contains a little-endian int32 sample count, two rail boxes as min/max float32 XYZ, an int32 vertex count, world-space float32 XYZ vertices and remaining int32 triangle indices. The capture count after Sample is one ahead of the zero-based CSV step. Captures triggered inside Sample use its current step.

West south had skin vertices inside a rail box on 53 steps at 20 ms per step. At CSV step 498 vertex 1474 was at (−6.2791, 0.2352, 73.5229) m inside the west rail. The 0.2552 m horizontal excursion at step 692 was below the rail and overstates the 3D intrusion. Use the signed point-to-box distance and actual contact records separately.

The flat collision surface is at y = 0.1432 m west and 0.1452 m east, within 6.5 m laterally and 10.5 m longitudinally of deck centre. Exclude the 1.5 m sloped shoulders. The table samples midspan only. The later fixture source logs raw counts and depths throughout the tow and fails above the provisional 0.05 m tolerance. Offline Roslyn checks passed. The recorded runs predate that gate.

### Diagnosis and proposed comparison pending lead review

CarcassSkin keeps copied bone lengths and clamps local rotations. The physics hull uses simplified colliders. The saved meshes lack simultaneous bone and collider transforms, so they cannot distinguish insufficient hull coverage from divergence of the copied skeleton. An offline rigid tilt and translation cleared all four snapshots with edge changes under 0.000001 m, but lifted mesh centroids by 0.996–1.184 m and moved individual vertices up to 2.84 m. Reject this workaround because it risks visible separation from the haul anchor.

1. After lead clearance, instrument the isolated fixture only. Pair each of the 14 articulated bodies and the cargo root with its render counterpart by the existing binding order and verify the hierarchy at activation. Record the original local pose, scale, collider shape and bind matrices once. Keep the haul anchor separate from the Root_M hull. Flag ambiguous or missing pairs.
2. At handoff, after settling, at hook and through each tow, sample the same post-Follow end-of-frame pose as BakeMesh. Key all records and photos to a single zero-based physics step and simulation time. Log Rigidbody and Transform poses separately to detect interpolation. Record world source and copied pivot positions, angular differences, joint gaps, active collider centres, orientations, radii and capsule endpoints. Never move either skeleton for the comparison.
3. Compute signed deck clearance for the sphere or capsule surface and signed 3D rail distance for the actual shape. Limit the deck calculation to its flat footprint. Keep broad-phase bounds, ComputePenetration results and collision callbacks separate. For each worst vertex log its index, four weights, contributing bones, rendered position and distance to the nearest active hull. Reconstruct a second position offline with identical weights and bind matrices using the corresponding source transforms. First reproduce the captured render vertices with the copied transforms to validate scale and matrix order.
4. Compare both meshes on identical physics samples. If source and copied skin both penetrate while the hull clears, inspect anatomical coverage and binding weights. If only the copied skin penetrates, isolate the first diverging parent and compare translation and angular limits. If the hull itself penetrates, escalate collision support to the lead. Compare edge growth and stretch for both meshes before recommending changes.
5. Preserve the baseline before another build. Repeat both spans in both directions after approval, review the worst deck and rail frames alongside entry, middle, exit and stop, and verify continued tow progress, anchor alignment and no floating. Report raw depth even below 5 cm. Remote playback and other species remain separate checks. No gameplay change or further build authorized by this handoff.

## T. rex jaw feasibility and airborne poses | 2026-12-14 UTC

### Jaw evidence and recommendation

The current TRexTarget.prefab maps all 48 bone slots to the TRex prefab. The renderer references mesh GUID `16dab8f2ad41ca64abad3dd2f72e60f1` under `Assets/Art/CreatureVisuals/SuppliedLargeCreatures/T-Rex_meshes[0]*.asset`. Decoding the serialized mesh with `Tools/Art/creature_mesh_audit.py` gives 4,322 vertices and 5,043 triangles. Zero-based Head_M slot 26 influences 1,258 vertices. Jaw_M slot 29 influences none. SuppliedLargeCreatureVisualBuilder.CoarseReferenceWeights explicitly transfers jaw weight to Head_M. The jaw transform exists and TRex_Attack.anim already drives it. Rotation alone cannot open this derivative's mouth.

The inverse jaw bind matrix places the hinge near (0, 4.0371, 4.2607) in mesh space. Joining coincident positions rounded to five decimals for analysis produces one connected surface. A whole isolated lower-jaw island cannot be selected this way. A diagnostic hard mask of vertices with positive Head_M weight, z > 4.26 and y < 3.75 selected 308 vertices and crossed 172 triangles. Rotating the selected points rigidly about mesh X through the hinge left the others fixed. At 5° the worst edge ratio was 2.11×. At 14° it reached 4.33× and 25 triangles exceeded 3× (initial edges ≥1 mm). This is a synthetic boundary stress test, not a prediction of full clip deformation. Reject the hard mask.

- Keep the visible head and neck action until a derivative passes review. Preserve the imported GLB, original prefab, clips, UVs, topology, bind matrices and collider rig. Work on an isolated copy after approval. Use a T. rex-specific post-transfer step so regeneration preserves a reviewed weight mask. Avoid changing the shared mapping for other species.
- Inspect both profiles and the mouth interior. Explicitly mark the mandible, attached lower teeth and lower lip. Lock the upper teeth, skull and neck. Keep coincident seam copies consistent where they represent the same surface. Blend through the hinge and cheek along surface connectivity. Transfer only a fraction of existing Head_M influence into Jaw_M. Preserve the sum and all unrelated influences. Review any vertex already using four slots before adding an influence. If upper and lower lips share geometry that must separate, stop for an art decision.
- Check authored motion before combining accents. TRex_Attack.anim local Z keys range from about −15.1° at start to −62.0° at 0.875 s and return by 1.833 s. The short strike accent peaks its jaw opening at 0.12 s and returns to zero by 0.24 s. A restored jaw could therefore open twice. Compare clip-only and combined playback and align the visible bite to the intended hit before acceptance. Verify idle, feeding, attack, finish and interrupted death into CarcassSkin. Inspect tooth crossing, lip seams, triangle flips, edge ratios, UV stretch and handoff continuity against the same poses on the original mesh.

### Leap capture review

Reviewed the actual 960×540 PNGs and `states.txt` under `Builds/CrewPreview/GaitChecks/20261214-023605-310-UTC/`. GaitCheck captures the first rendered airborne sample at phase ≥0.45 with the leap pose active. The trace reports peak displacement separately. This run predates WildlifeStrikePose.

| File | Peak rise / forward travel | Observations |
| --- | --- | --- |
| Raptor-Leap.png | 0.860 m / 1.950 m | Raised tail, bent knees, extended claws and open mouth read clearly. A long narrow spike extends forward from the rear foot beneath the tucked legs. Raptor-Run.png shows a similar stretched foot. |
| Compsognathus-Leap.png | 0.462 m / 2.400 m | Lower, flatter body arc. Thin lines trail from the feet toward the right beneath the body. Compsognathus-Run.png shows conspicuously elongated foot geometry at larger scale. The small leap silhouette limits diagnosis. |

Both controllers returned grounded. Both images include a separate dark object to the right. Neither shows the floor or target contact clearly. Do not infer a successful claw hit, clean landing animation or the cause of the foot artifacts from one airborne frame. Compare matched side and front close-ups of idle, run, takeoff, apex and landing. Track the longest foot edges and ankle/toe influences with the additive leap enabled and disabled at the same clip time. Verify the separate object against the observer's visible equipment before attributing it to either skin. No asset, code or build changes made for this review.

## Gait review | 2026-12-14 03:39:16 UTC

Reviewed all 26 native 960×540 PNGs and `states.txt` in `Builds/CrewPreview/GaitChecks/20261214-033916-665-UTC/`. Animation now advances across all six. **Visible foot deformation remains a blocker.**

### Evidence for motion

- The 03:33:57 run (`20261214-033357-204-UTC`) logged CullUpdateTransforms for all six. Raptor, Compy, Pachy, Iguanodon and T. rex reported visible Walk with RMS and peak both zero. Parasaurolophus stayed in Idle through 5.020 s and 6.024 m of root travel. That run only saved leap images. Both show compact feet compared with the long spikes in the new leaps. There are no frozen Walk PNGs in that folder.
- At 03:39:16, AlwaysAnimate was logged for all six. All 24 clip checks passed with visible skin and nonzero motion. Each number below compares two baked samples from the same settled clip, transformed to metres without actor translation. RMS measures movement across the mesh. Peak is the largest displacement of a single vertex. Neither identifies a stretched edge.
- The separate 03:43:01 field trace (`20261214-034301-643-UTC/states.txt`) records all six in Ecology walking with 0.202–0.310 m travel and 0.3284–2.2718 m peak skin motion. That trace contains no contact imagery.

| Species | Walk RMS m | Run RMS m | Attack RMS m | Idle RMS m | Run peak m | Run normalized time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Raptor | 0.196 | 0.110 | 0.216 | 0.026 | 0.514 | 1.2574 |
| Compsognathus | 0.063 | 0.123 | 0.066 | 0.013 | 0.397 | 1.8120 |
| Pachycephalosaurus | 0.242 | 0.219 | 0.433 | 0.039 | 0.755 | 1.8678 |
| Iguanodon | 0.204 | 0.455 | 0.472 | 0.041 | 1.729 | 0.5746 |
| Parasaurolophus | 0.317 | 0.768 | 1.462 | 0.097 | 2.516 | 0.6337 |
| T. rex | 0.724 | 1.348 | 0.969 | 0.039 | 4.205 | 0.3707 |

### Visual priorities

1. **Compsognathus and Raptor** share Velociraptor_New clips. In `Compsognathus-Run.png` each foot tapers into a long needle. The lower projection extends roughly 190 px horizontally from ankle to tip, compared with about 50 px for a compact idle foot. Walk and Attack also show pointed sheets. `Raptor-Run.png` has two long projections under overlapping feet and a sharply bent foreclaw. Both Leap frames repeat the foot spikes. Both controllers returned grounded after 1.950 m and 2.400 m forward travel respectively for Raptor and Compy. The controller result says nothing about visible toe contact.
2. **Iguanodon and Parasaurolophus** show large sheets of stretched skin. In `Iguanodon-Walk.png` a broad fan behind the leading toes spans roughly x=470–650 px. The rear foot also flares. Run repeats the fan and Attack widens the forward foot. In `Parasaurolophus-Walk.png` the forefeet form a joined-looking wedge. Run and Attack show a pointed, dark forefoot projecting forward. The muzzle also changes from a narrow tip at idle to a swollen shape in Run. Inspect wrist and muzzle weights separately.
3. **T. rex and Pachycephalosaurus** need a second view to distinguish leg overlap from skin distortion. In `TRex-Run.png` one foot points almost straight down while the other curls upward under the body. Lowest silhouette row is 499 versus 414 in Idle, an 85 px shift with the same root-relative camera. Walk and Attack keep a much more compact footprint. In `Pachycephalosaurus-Run.png` a thin diagonal strip crosses the near ankle above the planted-looking foot, and the far foot flattens sideways. Attack shows both feet converging. These staged frames have no floor reference.

The earlier animated set `20261214-024713-569-UTC` already shows these Run silhouettes. Across the 18 matched Walk, Run and Attack pairs, foreground mask disagreement was at most 0.08% of the union, rounded to two decimals. Masks use grayscale absolute RGB difference from each frame's top-left background above 5/255. Idle disagreement was 4.20–10.66%. The similarity of these single frames establishes that the foot shapes predate the latest culling change. It cannot establish temporal continuity.

For follow-up, sample the listed Run phases and adjacent frames from both sides plus front. Record longest affected edge IDs, absolute growth, ratios and influences on both endpoints, especially across opposing legs, ankle/toe and elbow/wrist chains. Compare a full stance interval against a visible ground plane before diagnosing foot sliding or penetration. Keep animation advancing during any weight trial. This review used saved files only.
