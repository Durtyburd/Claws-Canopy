# Offline dinosaur gait event review

**Keep runtime playback disconnected until the authority can confirm ordinary movement for the observed sample.** A walking clip can occur during a silent approach. No observer can safely grant permission from motion or visibility alone.

## Evidence available to an observer

| Source in Assets/Scripts/Prototype | Available information | Limitation |
| --- | --- | --- |
| PrototypeDinosaurVisual.cs | Local Animator state, unwrapped normalized time, transition and playback speed, plus observed root XZ | Local gait can include a pivot or an interpolated correction. Observer phase is local presentation time. |
| PrototypeHuntTarget.cs and PrototypeHuntTarget.TreeCover.cs | IsDead, Meal, Watching and Concealing. The latter combines TreeHiding, FogHiding and replicated low cover. | Active hiding omits the preceding tree or fog approach. Low cover includes selected stalking, freeze and cover cases. WaitingInCover has no SyncVar. |
| PrototypeHuntTarget.Leap.cs | Leaping and LeapPhase from replicated start time | A cleared leap does not guarantee ground contact. |
| PrototypeHuntTarget.Encounter.cs and PrototypeHuntTarget.Stalker.cs | Host owns AmbushActive, approach, warning, recovery and Raptor decisions | These private fields cannot authorize remote audio. The player rear deadline does not identify every silent approach. |
| PrototypeHuntTarget.cs and PairedGaitCheck.cs | SampleMovementMode comes from a development-only recording call. The paired fixture labels clients replica. | No production, per-sample permission exists in the reviewed sources. |

## Proposed contract

Use one scheduler per animal. A future authority must affirm ordinary travel for the same observed movement interval. Missing, stale, mismatched or revoked permission means silence. Do not reuse the last grant through a gap, interpolation delay or state change. Avoid sending private encounter details. No new network field or protocol is implemented here.

Withhold permission during cover approaches, hiding, stalking, freeze, ambush, the full silent Iguanodon encounter including approach and recovery, and any uncertain transition. Local blockers also veto a grant. Reset on despawn, teleport, ownership or visibility changes. Supply current validated ground support. Do not infer ground from an observer's disabled controller. A silent animal produces no deferred contact on return.

GaitEvents.cs uses increasing animator cycles including loop count, with provisional beats at 0 and 0.5. First and Second are alternating contacts, not identified feet. A fresh valid observation establishes an anchor. The next must cross one beat with horizontal travel. Reject gaps over 200 ms, phase advances of half a cycle or more, advances above 4 cycles/s plus 0.01 cycles, motion below 0.12 m/s or above 8 m/s plus 5 cm per sample. These are offline filters, not an authority or a substitute for explicit pause, teleport and hidden-state flags.

## Reproduction and results

Run `./Tools/Audio/DinosaurSteps/test_gait_events.ps1` in a fresh PowerShell 7 session from the repository. It exercises the pure C# source in memory. No Unity assemblies, player, playback or file outputs are required.

- The 212 rows in sweep_observations.csv project the 20261214-042502-115-UTC CrewPreview GaitChecks sweep onto time, normalized phase, grounded and root XZ (m03 and m23). The 138 Raptor and Compsognathus locomotion frames produced two contacts per recorded walk and run cycle with simulated ordinary permission. The 74 leap, landing and recovery samples produced none.
- fog_observations.csv contains the stable Iguanodon_Walk group from the matched, passing paired-gait-zf810iie reports. The 18 host FogApproach and 19 client replica samples each cross 1.5 cycles while advancing about 1.4 m. Denied host and unknown client permission suppressed both. Granting ordinary travel as a deliberate counterexample produced one contact per trace. Both tests supplied ground support to isolate permission.
- Synthetic controls exercise every blocker with explicit permission, invalid permissions, missing support, idle, jitter, pause, duplicate phase, reverse phase, state switch, large jumps, time gaps and phase wrap. The test does not establish foot planting, real network timing or other species' contact phases.
