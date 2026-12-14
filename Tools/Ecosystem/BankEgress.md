# South bank egress review

**Both bank walks reached dry ground.** The player stood with the camera above water, crouched fully underwater and stood back up. A separate driver exit onto the deeper riverbed left the camera underwater even while standing. That trial ended at the bed without a walk.

## Live verification at 11:58 UTC

The 14 December 2026 pre-night capture passed the verifier. I also checked the raw phase records, support changes, camera readings and wheel overlaps. Recheck from the project root with

```powershell
python -B Tools/Ecosystem/bank_egress.py Builds/CrewPreview/BankEgressChecks/20261214-115853-268-UTC
```

All three normal exits were allowed, detached the driver and placed the player at the returned coordinates. The solo host had no slot or listener. The dynamic truck settled under braking for 50 fixed steps of approximately 20 ms each. This tests the staged placements and scripted routes before night, without wildlife pressure. Capture validity does not establish safe parking, natural access by truck or recovery from arbitrary positions.

| Walk | Waypoints reached on walk ticks | XZ travel | First support above water | First SouthTerrain hit | Final X, Z after 25 hold ticks |
|---|---|---:|---:|---:|---|
| Direct | 57, 70, 113 | 9.040 m in 2.26 s | 31 | 60 | −26.0031, 58.1175 |
| Southwest | 85, 134 | 10.720 m in 2.68 s | 48 | 86 | −31.9991, 58.1115 |

The two bank placements drifted 0.2382 m horizontally during settling and exited on South sloping riverbank at (−26.9813, −1.4878, 66.6565). Each standing, crouched and standing-again camera sample matched its requested pose and measured immersion 0, 1 and 0 respectively, at Y +0.1622, −0.8378 and +0.1622. These are end-of-phase local camera readings. The feet crossed above water at walk ticks 28 and 43, ahead of the support points. Every walking tick was grounded with zero side flags and no stationary steps. The maximum XZ step was 0.0800 m. Both routes stopped within the 0.12 m waypoint tolerance and held on dry ground. The final goal errors were 0.1175 and 0.1115 m. The direct exit snapshot reported grounded false immediately after controller reactivation. Grounded was true from the first standing tick onward.

The bed placement drifted 0.0552 m horizontally while settling. Its first hit was River bed at Y −2.75. The player exited at (−26.9599, −2.6500, 70.0968), then settled to feet Y −2.6700. All 100 subsequent pose ticks had bed support. Camera Y was −1.0200 standing, −2.0200 crouched and −1.0200 standing again, with immersion 1 throughout the three samples. No trial recorded a standing-capsule overlap on foot.

### Truck penetration caveat

The verifier counts **records containing at least one truck penetration**. The settle phase includes initial sample 0 and tick 50. The separate exit snapshot shares tick 50's physics time. These counts include no player contacts because the truck penetration probe excludes the player.

| Trial | Settling | Exit snapshot | After exit | Total flagged records |
|---|---:|---:|---:|---:|
| Direct | 24 | 0 | 0 | 24 |
| Southwest | 24 | 0 | 0 | 24 |
| Bed | 31 | 1 | 100 | 132 |

Both bank trials showed wheel proxy overlap with the south bank on settle ticks 10–12 and 21–41, peaking at 17.60 mm on tick 35. Each had 38 individual overlap entries. Neither showed penetration at tick 50 or later. The bed trial had 138 wheel overlap entries on the two sloping banks, peaking at 10.39 mm on the north bank at settle tick 19. All 101 exit and later records reported a south-bank wheel overlap, reaching at most 0.0203 mm. The 132 bed records cover 131 distinct physics times. No chassis box penetration was recorded. Retain the bed camera result with this persistent wheel-contact caveat. The trial did not demonstrate a penetration-free truck resting pose, driving back out, or a player route from the bed.

## Earlier 11:47 baseline and offline predictions

### Measured exit and inferred camera

Source is the schema 2 capture Builds/CrewPreview/TruckExitTerrainChecks/result.json, run 2026-12-14T11:47:00.4776894Z, attempt bank-down. The file can be overwritten, so check the run timestamp. It records the allowed exit and five post-exit samples at ticks 0, 1, 5, 25 and 50. The player remained alive, detached, controller enabled and grounded at (−26.98128, −1.48776, 66.65654). The first hit was South sloping riverbank at Y −1.58776, normal Y 0.92964 (21.62°). Center and four rim probes found the bank. The truck drifted from Z 65.638 to 65.702 during the samples.

| Reference | World Y (m) | Relative to water Y −0.62 (m) | Camera submersion factor |
|---|---:|---:|---:|
| Bank support | −1.58776 | −0.96776 | — |
| Feet at release | −1.48776 | −0.86776 | — |
| Standing eye, feet + 1.65 | +0.16224 | +0.78224 | 0 |
| Crouched eye, feet + 0.65 | −0.83776 | −0.21776 | 1 |

TruckExitCheck.ReadTerrain writes waterGap from feet. The capture contains no camera sample. For an ordinary on-foot view, PrototypePlayer.ViewPosition uses EyeHeight and the local camera follows that position. RiverNightView.Submerged fades in from eye Y −0.54 to full at −0.79 within X ±150, Z 62–78. On-foot feet below −2.19 begin the standing transition and feet at or below −2.44 give full effect. Crouched thresholds are −1.19 and −1.44. The effect changes visibility and lamp behavior. No oxygen, drowning, swimming or buoyancy rule was identified in the inspected player path. The outside-base fall check below Y −15 is distinct.

### Routes to dry ground

I reconstructed ForestRiverBanks.BuildSide from the SouthTerrain edge, using its one-metre X subdivisions, shoreline formula and triangle winding. At the captured XZ the reconstructed Y was −1.587760, within 0.000002 m of the first hit. Both routes follow upward support at no more than 0.05 m horizontal sample spacing. Their maximum sampled grade was 21.62°, below the saved Player controller's 45° slope limit. The largest adjacent height change was under 0.020 m. These are surface profiles without live controller sweeps.

1. **Direct south and through the gap.** Hold X −26.98128 and decrease Z. Support reaches the waterline at Z 64.207 after 2.450 m horizontally. Reach dry SouthTerrain at Z 62, Y −0.05 after 4.657 m horizontally or 4.921 m along the bank. Turn toward (−26, 61.5) then proceed to (−26, 58). Total horizontal distance is 9.258 m. The flat section avoids the two bank rocks by passing between them.
2. **Southwest alternative.** From the same exit go diagonally to (−32, 62), then south to (−32, 58). This moves away from the truck on the east side. Horizontal distance is 10.846 m, about 11.034 m along the profile. Use this if the first approach is obstructed. Both routes end before the trees farther inland.

The rock_3a instances near Z 60 have enabled nontrigger mesh colliders. Their transformed mesh X bounds are approximately [−36.634, −33.366], [−30.644, −27.356] and [−24.473, −21.527]. The direct continuation at the original X would leave just 0.074 m beyond the 0.30 m player radius against the middle rock's conservative X bound. Centering at X −26 gives at least 1.056 m beyond that radius. The X −32 lane gives the same minimum. These are lateral bounds at the rock row, excluding other actors. Runtime bank construction deactivates old edge cue boxes. A moving truck, cargo, wildlife or a different actual landing could invalidate a route. The trace has no commanded walk, held crouch, camera capture or return-to-truck trial.

### Deeper supported comparison

At the captured X, moving north first reaches the exposed River bed box at Z 69.6, 2.943 m from the exit. The continuous slopes terminate at Z 69.6 and 70.4. **Use Z 70 for the bed control** so a standing capsule's 0.30 m footprint has 0.10 m spare to either bank seam. At (−26.98128, −2.75, 70) the surface is 2.13 m underwater. A release 0.10 m above it gives feet Y −2.65, standing eye −1.00 (0.38 m underwater) and crouched eye −2.00. Both predicted factors are 1. A standing camera can already submerge on the sloping approach before the bed.

For a prospective truck exit aimed there, yaw 0° and nominal truck X −23.58128, Z 69 compensate the saved side offset (−3.4, +1). This is a target projection only. The truck spans sloped supports and may rock or drift. Measure the settled yaw and lowest active collider B. The current TryDriverExit probes from B + 3.25 down 4.5 m and rejects a surface above B + 1.25. A bed hit therefore requires B between −4.00 and −1.50, valid first-hit support and standing clearance. Log whether the actual first hit is bank or bed and whether a normal exit was accepted. A placement on the bed alone cannot establish that the truck can exit or drive out from that pose.
