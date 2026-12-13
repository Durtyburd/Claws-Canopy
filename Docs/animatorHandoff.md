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
