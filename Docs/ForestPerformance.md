# Forest budget inventory

Generated 2026-12-13T06:55:45.1342720Z from the saved scene. This is not a frame-rate benchmark.

| Metric | Count |
|---|---:|
| Active renderers | 770 |
| Static renderers | 680 |
| Unique meshes | 43 |
| Unique materials | 50 |
| Triangles across all instances | 185276 |
| Triangles across unique meshes | 35283 |
| Enabled colliders | 332 |
| Enabled lights | 8 |
| Shadow-casting lights | 1 |

Scenery is assembled in the Editor; it has no per-tree scatter/update scripts. Distant scenery should have no collision. Dense foliage remains a draw/overdraw concern; static flags alone do not prove batching or adequate performance. Profile headlights, creature simulation, loaded truck physics and 1–4 players together in the player build.
