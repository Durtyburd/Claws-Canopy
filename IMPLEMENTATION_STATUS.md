# Implementation evidence

Working title only: Claw & Canopy. Updated December 13, 2026.

Latest checkpoint: forest art pass using existing tree, fern, rock, building and timber prefabs is saved. Shaped textured terrain and hunt spurs added. Forest host smoke passed again at 06:17:58 UTC (including both physical bridge crossings and delivery). Updated forest Windows build succeeded at 06:19:12 UTC. Normal and `-csdev` developer shortcuts were created beside the executable. Source launch gating is packaged; shortcut input verification remains open.

Confirmed gameplay answers now live in [DesignDecisions.md](Docs/DesignDecisions.md); these are planned requirements, not automatically implemented systems.

- Windows development build: Unity's latest BuildReport confirms Succeeded at 05:47:16 UTC. Packaged `Assembly-CSharp.dll` updated at 05:47:06 UTC. The launcher executable's timestamp is unchanged because Unity reuses that binary; it cannot identify gameplay freshness by itself.
- Recovery host smoke: passed spawn, sight/cover/memory, night start, development flight, corpse spawn, truck movement, kill, hook, secure, delivery and duplicate rejection. Source result: `prototype-play-result.txt`.
- Forest: generated `Assets/Scenes/LoggingForestBlockout.unity`; two banks, visual river, two bridges, road loop, giant trunk colliders and fern mesh. Route/bridge validation is in progress. This is a blockout, not final art or complete water gameplay.
- Cheats: F5 menu and double-Space flight implemented in development builds. Flight/spawning passed host API checks; standalone keyboard/menu interaction has not yet been verified.
- Still unverified: real remote-client play, loaded turns/large-body towing over the full forest route, performance, long sessions and reconnects.
- Still pending: imported character visuals, animations, multi-bone ragdolls, production rescue/death lifecycle, species AI migration, AI hearing/proximity voice, Compys, complete shop/upgrades, contracts and persistence.

The active delivery order remains: playable recovery package, forest blockout, raptor/player integration and ragdolls. See [detailed roadmap](Docs/Roadmap.html).
