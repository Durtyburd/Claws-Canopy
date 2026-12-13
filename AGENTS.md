# Project working instructions

## Questions and decisions

Seth directs every Dino Game agent to verify facts and avoid assumptions. Check the current project, explicit instructions and approved decisions. When information is missing, ambiguous or conflicting, ask the project lead before taking any action that depends on it. Include the question, evidence and relevant options. The lead answers from confirmed information or asks Seth. Keep independent, confirmed work moving. Pass this rule to every delegate.

If direct communication is unavailable, record the question in your handoff for the lead. Silence is not approval.

New third-party art, audio and other game assets must be free for commercial game use with no required attribution. Check the specific asset terms and record the source and license internally. Skip anything ambiguous.

Use the shared forest review in [PROJECT_AGENTS.md](PROJECT_AGENTS.md) for environment milestones. Project Codex roles live in .codex/agents. Use the project tracker for handoffs. These roles operate independently of external assistants and paid generation tools.

“Claw & Canopy” is the working title only. Do not assume final branding or rename project folders, namespaces, assets or external identities without a deliberate migration.

User workflow: continue through roadmap tasks after each milestone, use existing assets, update the playable Windows build and push tested source milestones periodically. Use lighter models for bounded suitable agent work; do not select higher-tier models. Preserve unrelated local edits/deletions when staging. Developer launch uses the exact `-csdev` shortcut flag; ordinary launches keep cheats disabled. Confirmed design answers are maintained in [Docs/DesignDecisions.md](Docs/DesignDecisions.md).

Read [CODE_GUIDE.md](CODE_GUIDE.md), [PROJECT_AGENTS.md](PROJECT_AGENTS.md) and the relevant sections of [REVAMP_PLAN.md](REVAMP_PLAN.md) before project changes. Use actual scripts/scenes as the source of truth; distinguish implemented behavior from proposed features. CLAUDE.md is additional historical context.

Every animal and the main character require articulated ragdoll physics. Use creature_rigging_animation for rig changes and environmental animation. Verify the transition from live movement to physics per character before accepting a rig.

Preserve the existing domain organization, Inspector sections, clear method names and useful explanatory comments. New/changed first-party scripts must document purpose, setup, collaborators and non-obvious state/lifecycle assumptions. Document API effects and tunable units where useful; avoid comments that merely restate code.

Do not reorganize third-party source or generated folders. Preserve Unity asset .meta files and GUIDs; do not rename serialized fields/types or move shared assets as a cosmetic cleanup. Coordinate one writer per shared scene/prefab/settings file. Keep patches scoped and preserve other work.

Use new Input System and the project's performance constraints. Do not infer co-op, ragdolls, quota or delivery support merely from imported packages or planning documents. For behavior changes run appropriate checks and report evidence/limitations. Update code notes and the code map when behavior or ownership changes.

At meaningful iteration checkpoints, append a brief worked/failed/adjustment entry to [ITERATION_LOG.md](ITERATION_LOG.md). Keep it to three short bullets and roughly a minute or less. Record evidence and practical changes; skip routine call-by-call history and do not duplicate planning documents.

At occasional meaningful visual/playable checkpoints, save an actual game screenshot in `updates/` with a dated filename and a short caption. Inspect it before claiming capture success. Do not substitute concept art or unrelated desktop/browser screenshots. Keep this lightweight.
