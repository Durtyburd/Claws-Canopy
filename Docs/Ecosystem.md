# Forest ecosystem proposal | 2026-12-13

Base 72325ba, working_dinosaurs. The packaged LoggingForestBlockout uses Unity 6000.3.11f1, URP 17.3, Mirror, CharacterController and ForestHabitat. AI Navigation is installed but the forest has no baked navigation data. Keep one server brain per target, existing staggered clocks, locomotion probes, sight samples, attack RPC, replicated health/death and cargo identity. Legacy EnemyAI, DinoSpawner and immediate harvest rewards belong to a different loop. No second motor, client brain, new manager object or scene migration.

Lead/network and Unity/world reviews assigned wildlife, its host check and target integration to ecosystem. Session owns spawn/reset, economy owns offers, claims and receipts, art owns clips and ragdolls. Audio and player owners supply discrete noise evidence. QA owns packaged comparisons. Level design retains indexed ferns/sorrel and river banks with a same-bank movement constraint. No new assets.

1. Audit and index the host population once per queried frame including mobile corpses. Reset on expedition and invalidate on removal or test relocation. Check negative coordinates and late removal.
2. Use species rules for prey, view angle, social response and contact damage. Compare hunger and thirst utilities under existing commitments. Danger interrupts. Store only short-lived evidence. Verify blocked acquisition and no damage through cover.
3. Stage a hungry TRex and Compsognathus. Observe flee, pursuit, lethal contact and feeding without forcing damage. Preserve a living reserve and salvage. Compare with autonomous roaming.
4. Reuse drinking, grazing and finite scavenging. Propagate panic one visible hop so two animals cannot renew fear forever. Test blocked transmission and expiry.
5. Keep Iguanodon cover stalking. Give Pachycephalosaurus a telegraphed committed rush and recovery. Raptor groups, solitary TRex, Parasaurolophus herding and Compy scavenging use shared rules. Legacy-only Pteranodon (flight and carry) and Stegosaurus (generic ground AI) need approved forest rigs and locomotion before spawning. Legacy nest guarding, flanking and roar are separate design work.
6. Keep fixed authored starts and capped groups without mid-night replenishment. Throttle distant decisions while retaining urgent updates. Measure query counts, displacement and live numbers. Regional quotas need full-night economic data.
7. Run packaged checks and compare 1/2/4 peers. Require one death, matching cargo value, client brains absent, one claim winner, late join consistency and clean disconnect. Profile frame p95 against 16.67 ms on designated hardware, CPU, GC, traffic, encounters and state occupancy over multiple nights. Seeded decisions cannot guarantee identical physics. No designated baseline found.

Risks include stale towed carcasses, target switching, obstacle loops, headless rendering differences and resource loss despite a live reserve. Keep telemetry host-side. Review actual movement before changing spawn density.

Design references include [Unity 6.3 Linecast](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Physics.Linecast.html), [spatial partitioning](https://gameprogrammingpatterns.com/spatial-partition.html) and [local escape waves in fish](https://pubmed.ncbi.nlm.nih.gov/26064630/). Social response is fictional gameplay tuning.
