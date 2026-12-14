# Driver exit on forest terrain

## Four support rays, schema 3

The Windows development capture at 2026-12-14 12:06:59.2422854 UTC recorded seven complete attempts. All seven dispatch decisions matched the probes and all seven outcome checks passed. The only change from schema 2 was refusal on the west rail. Its top was the actual first hit and the standing capsule was clear. Both longitudinal rays hit the rail, while the lateral rays hit surfaces more than a metre lower. The driver remained seated through tick 50.

| Attempt | Rim height differences from first hit in metres (+X, −X, +Z, −Z) | Result through tick 50 |
|---|---|---|
| Deck | 0, 0, 0, 0 | Exited, grounded |
| Inside rail | 0, +1.110, 0, 0 | Retained at capsule check |
| Rail top | −1.110, −1.127, 0, 0 | Retained at rim check |
| Ridge up | +0.060, −0.061, 0, 0 | Exited, grounded |
| Ridge down | +0.060, −0.060, 0, 0 | Exited, grounded |
| Bank down | −0.010, +0.001, −0.119, +0.119 | Exited, grounded 0.868 m below visual water |
| Bank across | −0.010, −0.002, −0.119, +0.106 | Retained at upper height limit |

All four diagnostic rays start 3.25 m above the truck bottom at world-axis offsets of 0.30 m and extend 4.80 m down. The fixture saves all first hits even when the live method exits early. The older five-point footprint starts near the feet and can miss elevated surfaces, as seen inside the rail. The four rays sample discrete points and cannot exclude every diagonal ledge or gap.

The separate 12:06:45.5874785 UTC flat run passed all 16 outcomes, eight exits and eight refusals. It records center support and actual player states without rim rays. Replay the latest files from the repository root with

```powershell
python -B Tools/Controls/verify_truck_exit_terrain.py Builds/CrewPreview/TruckExitTerrainChecks/result.json
python -B Tools/Controls/verify_truck_exit.py Builds/CrewPreview/TruckExitChecks/result.json --require-safe
```

The terrain verifier reports capture integrity, dispatch consistency and schema 3 outcomes separately. A nominal rail attempt that misses the actual west rail top cannot pass the outcome check.

## Original run, schema 1

**The across-grade exit placed the player beneath the riverbank.** The truck drifted 0.225 m before the attempt. At the resulting exit XZ (−27.003, 64.227), the down ray began at Y −1.155, already 0.528 m below the bank measured by the higher ray. The first hit was the riverbed at −2.750. The standing capsule was clear there. The controller remained grounded on the riverbed with feet 2.042 m below the bank after one second. A grounded flag alone misses this failure.

The [Windows development capture](TruckExitTerrain-20261214T114338Z.json) began at 2026-12-14 11:43:38.3341300 UTC. Original SHA-256 `aa1d78674613cd08e042ecb61ae0dad402edd801a1f2ec6a9ee1efdf6c8643a4`. Recheck it from the repository root with

```powershell
python -B Tools/Controls/verify_truck_exit_terrain.py Tools/Controls/TruckExitTerrain-20261214T114338Z.json
```

All seven decisions matched the measured first-hit and capsule checks, the actual TryDriverExit result and the ordinary LeaveTruck transition. Values below are metres in world coordinates. Drift is horizontal root displacement over 50 braked physics ticks. Final feet Y is measured 50 ticks after the attempt.

| Attempt | Drift | First hit Y | Decision | Initial → final feet Y |
|---|---:|---|---|---|
| East deck | <0.001 | deck 0.145 | exited | 0.245 → 0.225 |
| Inside rail | <0.001 | deck 0.145 | refused, capsule overlapped west rail | stayed seated |
| Rail top | <0.001 | west rail 1.255 | exited | 1.355 → 1.335 |
| Ridge uphill | 0.126 | road 1.818 | exited | 1.918 → 1.904 |
| Ridge downhill | 0.129 | road 1.415 | exited | 1.515 → 1.501 |
| Bank downhill | 0.238 | bank −1.588 | exited | −1.488 → −1.488 |
| Bank across grade | 0.225 | riverbed −2.750 | exited | −2.650 → −2.670 |

The rail hit was on the measured west rail collider at X 58.660 and Z 71.000 with an upward normal. At tick 50 the center and both longitudinal samples were 0.080 m above the rail. The two lateral rim samples were 1.190 and 1.207 m above their respective surfaces. The downhill bank supported the player with feet 0.868 m below the visual water plane. These observations leave narrow footing and water policy open.

All six released players were grounded at tick 50 with no standing capsule overlaps. Truck penetration counts were zero at setup and dispatch. At settling tick 25 the ridge pair recorded two each and the bank pair recorded one downhill and two across. The raw file preserves all measured contacts, including the seated player's overlap with the truck.

## Raised ray, schema 2

The 2026-12-14 11:47:00.4776894 UTC live rerun produced seven consistent decisions. Only the across-grade bank decision changed. At the same XZ the legacy ray still hit the riverbed with no capsule overlaps. The raised ray found the bank 0.528 m above the limit. The driver stayed seated through tick 50. The rail-top and downhill bank exits remain accepted.

The fixture now casts from 3.25 m above the measured chassis minimum down 4.50 m. The first hit above the original 1.25 m upper limit rejects the attempt before capsule clearance. A separate 2.50 m ray from the old origin records the legacy first hit and candidate overlaps at the same instant. Neither diagnostic ray moves the driver. The verifier selects the calculation by capture schema.

Run `python -B -m unittest discover -s Tools/Controls -k reverse_exit` for offline coverage. The layered bank test feeds both heights to the extracted production method, checks that the driver retains control and receives one rejection, and requires zero clearance queries. Restoring the original ray in a temporary extraction reproduced a failure. The suite also checks both inclusive height limits and positions 1 mm outside each. These scripted surfaces do not simulate Unity physics.

To collect a fresh result, use a standalone Windows graphics development player with `-csdev -cs-truck-exit-terrain-check` alone and leave inputs idle. The isolated slotless host writes `TruckExitTerrainChecks/result.json` beside the executable. Pass that file to the same verifier. The [survey](../Ecosystem/ExitTerrain.md) supplies initial poses. The truck remains dynamic. This single local run measures short-term support and does not test walking away, drowning, multiplayer or recovery after a forced exit. The separate sixteen-case flat fixture retains its own flag and output.
