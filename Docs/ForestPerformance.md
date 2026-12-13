# Forest budget inventory

Generated 2026-12-13T16:59:36.7585046Z from the saved scene. This is not a frame-rate benchmark.

| Metric | Count |
|---|---:|
| Active renderers | 858 |
| Static renderers | 678 |
| Unique meshes | 152 |
| Unique materials | 50 |
| Triangles across all instances | 196912 |
| Triangles across unique meshes | 49439 |
| Enabled colliders | 332 |
| Enabled lights | 8 |
| Shadow-casting lights | 1 |

Scenery is assembled in the Editor; it has no per-tree scatter/update scripts. Distant scenery should have no collision. Dense foliage remains a draw/overdraw concern; static flags alone do not prove batching or adequate performance. Profile headlights, creature simulation, loaded truck physics and 1–4 players together in the player build.
