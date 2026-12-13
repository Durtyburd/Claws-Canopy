# Staged wildlife replication evidence

Run `python -B Tools/Multiplayer/wildlife_evidence.py --build Builds/WildlifePreview` from the project root with the integrated Windows development player. The two players share the existing KCP test port 17984. Run separately from the ordinary wildlife check. The launcher prints a new evidence path under the user's temporary directory, waits 45 seconds for host readiness and 140 seconds after starting the observer. It only manages the child handles it created.

Run `python -B Tools/Multiplayer/test_wildlife_evidence.py -b` for offline checks without Unity.

## Evidence contract

The launcher creates an exclusive `wildlife-pair-<token>` directory, writes run.txt and passes the token via `-cs-wildlife-evidence` to both players. Each role claims its own joined file exactly once. Normal builds and ordinary paired checks retain the existing output directories and behavior.

Each phase produces host and observer JSON files via temporary writes and rename. The observer resolves the two network IDs from Mirror's spawned objects and reads the replicated prey cargo ID, salvage, death flags, predator health and meal. Only the host can confirm the AI's actual target. The observer records zero for that field. A passing run needs both role result files, all sixteen samples, matching identities, and successful child exits.

| Phase | Expected observation |
| --- | --- |
| live | Living Compy at 90, living T. rex at rest |
| death | Same Compy dead at 68. Feed may already have begun. |
| feed | T. rex feeding on the bound prey at 68 |
| release | Rest after one serving, value 54 |
| refeed | Feed again on the same remains |
| interrupted | Rest after one point of damage, value still 54 |
| finalfeed | Feed again with reduced health |
| fatal | Predator dead at zero health, meal Rest, value still 54 |

The nonlethal interrupt measures staged state delivery. The helper suspends the predator's update only while awaiting that acknowledgment, for at most five seconds, and restores its prior enabled state in finally. It cannot establish natural interruption timing or visual bone motion.

## Integration hooks

- In PrototypeEnvironmentBuildCheck.StartRequested, route the wildlife output through `WildlifePairEvidence.Route(check._output)` before creating directories and writing the initial result.
- At WildlifeCheck.Run entry read `var evidence = WildlifePairEvidence.Current;`. In the existing observer loop, after inspecting the roster, evaluate `bool linked = evidence == null || evidence.Poll();` on every ready sample. Require `paid && released && linked` to finish.
- On the host, use `if (evidence != null) foreach (var tick in evidence.Sync(phase, rex, compy)) yield return tick;` at each point below. Forward yields directly so errors reach the existing outer guard.
- Place live just before the final hunt stage, death inside the first death branch, feed before setting ate on the first observed feeding frame, and release after the hunt assertions.
- Keep the original early observer departure wait only for `paired && evidence == null`. In the two existing interruption attempts, use refeed or finalfeed before TakeDamage, then interrupted or fatal after the assertion. For the opt-in run only, wait for observer departure after the loop before disabling the actors.
