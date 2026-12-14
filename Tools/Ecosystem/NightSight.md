# Night sight at recorded forest starts

## Species-height regression update

The map counts and panel outcomes below preserve the pre-change 1.2 m baseline. The current host regression uses Raptor 1.20, Compy .40, Pachy 1.35, Iguanodon 3.70, Para 3.90 and Rex 4.00 m. Run `python -B -m unittest test_night_sight test_shelter` from Tools/Ecosystem. On level ground at 18 m with a red lamp, the three tallest species miss both standing and sprinting players because both 3D rays exceed 18.04 m. The other three retain sight. The Compy now loses the .8 m panel sightline and the Iguanodon sees over 1.6 m. The fog regression confirms Iguanodon and Rex reject the exposed 3.5 m goal, reach the 4.5 m shelter and remain concealed on revalidation.

The preview used `-csdev -cs-gait-check -cs-eye-sample`. Pass its run directory to `analyze_gait_eyes.py` for individual marker summaries and `compare_eye_skin.py` for same-frame Raptor and Compy baked vertices. CrewPreview 20261214-044400-829-UTC passed all 26 frames. Across 18 settled windows, the median of the three phase medians of pooled Eye_L/R heights, excluding EyeEnd, supplied the rounded heights above. Windows cover portions of the clips. Head_M and eye helpers are rig pivots. Neither small mesh had vertices directly weighted to Eye_L or Eye_R. This evidence does not identify rendered pupils.

## Archived shared-height baseline

Run `python -B Tools/Ecosystem/test_night_sight.py` with PowerShell 7 for extracted host decisions, and `python -B Tools/Ecosystem/night_opportunities.py` for saved-map estimates. The latter reads local GaitChecks, so later runs can add samples. The snapshot in night_opportunities.txt lists the 11 runs used here. Builds may differ and these logs contain neither initial yaw nor approach routes.

## Opportunities

All 165 recorded actors began beyond maximum sight and footstep range of every deployment lane. The closest was a Compy at 40.28 m from a lane. The following counts use synthetic standing or sprinting players facing the animal. Each animal faces the player. Sight counts are off / red / white out of retained sites. Standing and sprinting give identical sight results.

| Species | Starts | Closest hatch m | 8 m | 15 m | 25 m |
|---|---:|---:|---|---|---|
| Raptor | 33 | 42.60 | 207 / 224 / 224 of 230 | 0 / 167 / 192 of 225 | 0 / 0 / 155 of 213 |
| Iguanodon | 11 | 49.98 | 64 / 78 / 78 of 78 | 0 / 53 / 65 of 76 | 0 / 0 / 44 of 69 |
| Para | 33 | 55.37 | 212 / 228 / 228 of 232 | 0 / 210 / 215 of 243 | 0 / 0 / 169 of 231 |
| Rex | 11 | 58.29 | 70 / 74 / 74 of 77 | 0 / 51 / 58 of 72 | 0 / 0 / 40 of 65 |
| Compy | 55 | 40.28 | 309 / 344 / 344 of 374 | 0 / 267 / 297 of 381 | 0 / 0 / 233 of 377 |
| Pachy | 22 | 43.14 | 133 / 148 / 148 of 148 | 0 / 120 / 143 of 164 | 0 / 0 / 95 of 140 |

Eight bearings per radius per logged actor. Retain same-bank terrain with normal Y ≥ .90, outside the horizontal trunk radius plus .30 m. Test rays to head and chest against serialized terrain sampled every .5 m or less and 115 redwood capsules. Approximate 91 grass trigger boxes by player bounds, use .08 m ground offset, integrate three fog banks numerically and reject transmission ≤ .35. These are conditional facing opportunities. Unmodeled obstacles, terrain between samples, trigger edges, moving actors and actual facing can change them. No claim about spawn rates, route accessibility or observed attacks follows.

## Hearing, seeing and attacking

The C# matrix uses extracted PrototypePlayer.Visibility and FootstepReach with synthetic controller velocity, the existing host decision harness and actual PrototypeSight. It exercises six species × 13 distances × three lamp settings × two speeds × five conditions (clear, rear, wall, fog, player in grass). Upright unencumbered player, single neutral animal outside ambush grass, no peers, no tree shelter. Current prefab sight is 22 m with an 80° half-cone. Off, red and white give ceilings of 11.44, 18.04 and 33 m. Grass multiplies them by .6. The host rejects a root distance ≥33 m. Ray height also matters near each limit.

Standing still gives no step cue. Grounded 6 m/s sprint gives 12 m, including all retained 8 m samples and none at 15 or 25 m. A missed sighting can yield 1.15 s of turning on a 4 s cooldown, even behind a wall. Other tasks can suppress this. No unseen trial acquired a target or started an attack. A Rex listening behind a wall switched to pursuit only after fresh sight.

- Rex pursues an exposed player on open sight. Cover can take priority farther than 10 m.
- Raptor froze facing a watching player at 2 and 8 m. Continuous notice for 1.2 s allows commitment at ≤5 m or retreat farther away. Raptor responses start within 12 m.
- A lone open Compy saw the player but stayed in ecology. Horde recruitment requires a suitable peer and personal sight within the existing group checks. The initiator threshold is 10 m.
- Solo Para fled at 2 and 8 m and watched at 15 m. The 12 m response and ≤5 m stampede opportunity depend on the group.
- Iguanodon and Pachy watched at 8 m and pursued at 2 m. Iguanodon rear ambush is a different branch when the player looks away.

Ordinary pursuit requires current sight and ≤2.5 m to start a close strike. Impact rechecks sight and ≤2.65 m. The regression inserted a wall during the wind-up for Rex, Iguanodon and Pachy and observed no damage. Existing synthetic fixtures stand in for player damage and exclude lethal presentation.

## Height-dependent occlusion

HasSight always originates 1.2 m above the root. In CrewPreview TreeHideChecks/20261214-031242-051 the Iguanodon stable Head_M Y was 4.166 m and root Y was .102 m, giving 4.064 m relative height. Two peek samples give 4.150 and 4.116 m. These are hide poses. No comparable living world-space head measurements were identified for the other five species. Compy fitted height is .43246 m, so the shared ray starts .768 m above that nominal body extent.

The regression puts a thin panel 1 m ahead with a player 8 m away. A 1.6 m panel blocks the gameplay ray while a comparison ray at the captured Iguanodon height clears it. A .8 m panel leaves Compy gameplay sight clear while the fitted-top comparison is blocked. Both comparisons keep XZ fixed. Neither height is a measured eye location. Forest solid-ray sensitivity also goes both ways because trunk bases are rounded. Changing only Y yielded seven current-only and zero comparison-only Iguanodon sites, and 14 current-only and 32 comparison-only Compy sites, before fog and lamp gates. The shared origin creates a repeatable occlusion discrepancy. Whether it should change is a design decision. A packaged comparison of head position, actual sight rays and visible player pixels across all six would establish how often the discrepancy matters.
