# Local Unity checkpoint automation

Tools/Build/checkpoint.py queues the existing .prototype-request protocol and waits for fresh Unity results. Unity must already be open on this project. The launcher does not start an Editor, save scenes, or create success results. Run with Python 3 from any directory, or use Tools/Build/RunCheckpoint.cmd.

prototype-validation/checkpoint-status.json is atomically rewritten with profile, step, timestamps, progress, and final state. The adjacent lock serializes checkpoint runs. A stale lock is removed only when it contains a valid PID that the OS confirms is gone; malformed or live-PID locks stop for manual inspection. Existing request files are never overwritten.

Creature scale profiles store height, overall body length and wingspan in metres (one Unity unit per metre). The scale library creates only missing defaults and preserves authored profile assets. Preview captures are disposable art comparisons, not evidence of gameplay support. Scale-profile ownership and target references are documented in [CreatureScale.md](CreatureScale.md).

## Profiles

| Profile | Work |
|---|---|
| scale | Refresh; creature scales; player/dinosaur visuals; forest hunt placement; scale previews; supplied visual check; forest and loaded recovery smoke; forest build; packaged model check. |
| models | Same visual/recovery/build/check flow, skipping scale defaults, hunt relocation, and scale previews. |
| quickrefresh | Explicit refresh and full script compilation checkpoint. |
| validate | Refresh, recovery yard validation, and forest audit. No packaged model check. |
| forest-audit | Refresh and forest audit only. |
| package | Build and packaged model check after relevant source/Play checks have already passed. Does not repeat those checks. |
| model-check | Probe the existing packaged EXE only; does not compile, build, or verify newer source. |

Each Editor request must return a result written after dispatch. Play checks time out after 180 seconds, ordinary Editor commands after 60 seconds, explicit compilation and builds after 240 seconds, and the packaged model-check process after 60 seconds. A prior run's result cannot satisfy a current step. Failures stop the profile and remain in the JSON status file.

For live monitoring, `prototype-validation/checkpoint-status.json` reports the profile and current step; adjacent `checkpoint-status.txt` provides a short summary in `WatchProgress.cmd`. Project-root `prototype-result.txt` reports the latest Unity command result. The full scale profile passed end to end at 16:18 UTC on December 13, 2026. A subsequent targeted package profile passed at 16:21 UTC after the capture staging correction. Visual acceptance remains a separate inspection.

The packaged check launches Builds/RecoveryPrototype/ClawCanopyPrototype.exe with -csdev -cs-model-check as its own child process, then requires a fresh ModelChecks/result.txt beginning with PASS. Timeout handling terminates only the process started by this runner.

Fresh non-empty PNG captures are copied unchanged into `updates/` with UTC timestamps and listed in the JSON result. Inspect the images before claiming visual acceptance; a completed script cannot judge their appearance.

## Unity integration contract

RecoveryYardBuilder calls PrototypeAutomationStatus.RequestCompilation() for refresh. Explicit checkpoints clear the script build cache to ensure a compile completion event even when source is unchanged; ordinary editing keeps Unity's incremental behavior. Run full checkpoints at milestones rather than after each small edit. Compiler diagnostics and Unity's global failure flag are checked after compilation and asset updating stop. Call EnsureBuildReady() immediately before the explicit build pipeline. It rejects dirty loaded scenes or pending/failed compilation and never saves or discards scenes. Catch the exception through the existing request result channel.

This runner does not launch Unity or cover remote co-op input. Keep the Editor open on the intended project while a profile runs.

## Supplied roster and border profiles

- supplied-assets: explicit compilation, player/creature authoring, hunt points, rejected-camp removal, forest border, four-species pose checks, forest and loaded smoke, build and full assets probe.
- supplied-assets-verify: resumes at rejected-camp removal after the earlier authoring steps have already passed.
- visual-refresh: regenerates creatures/starts, removes rejected camp, rebuilds border, checks poses/host recovery/inventory, then builds and probes.
- border-polish: border, inventory, build and full assets probe after relevant gameplay checks have passed.
- assets-package and assets-check: build plus full assets probe, or probe the existing EXE only. They do not validate newer unbuilt source.

The explicit packaged -csdev -cs-assets-check captures all four dinosaurs and a visual-only crew fixture, checks articulated deaths and camp absence, and verifies border mesh persistence without added physics/lights. It does not establish remote co-op or final deformation quality. visual-refresh passed at 16:55 UTC; the final border-polish package/probe passed at 17:01 UTC on December 13.
