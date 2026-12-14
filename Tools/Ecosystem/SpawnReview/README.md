# Forest starts at 04f8297

## Offline exhaustion and relocation trial

Run `python -B Tools/Ecosystem/SpawnReview/test_spawn.py` with PowerShell 7. The Python test extracts the current SpawnForest method verbatim, then produces a second copy with the experimental search in memory. SpawnFixture.cs supplies synthetic ray, capsule, movement and network spawn substitutes. Output is recorded in relocation.txt. No game process is needed.

With every capsule blocked, production placed one unchecked Compy at (-39,0,39) and omitted four. With only the first site clear, it placed a valid leader and omitted four. The trial instead reports one failed home and four skipped dependents in the first case, and four explicit omissions in the second. A normal open start matched production positions and the next random draw.

After 120 normal attempts the trial checks at most 25 additional sites per exhausted member. It sorts a 5 by 5 lattice at 5 m intervals by distance around the authored fallback for leaders or the accepted leader for followers. One yaw per site advances by 137 degrees without consuming the night random stream. Same bank, original leader bounds, terrain name and slope, origin exclusion, spacing, body clearance and both travel checks apply. Each exhausted member adds at most 25 raycasts, 25 capsules and 50 CanStep calls, each of which can perform further queries in Unity. A complete 15-member roster has an upper bound of 375 extra candidate sites.

All six species placed full requested groups on both artificial banks, using prefab dimensions. Fractional coordinates deliberately keep the safe island outside the normal integer leader draws. The fixture rejects blocked, steep, missing, wrong-surface, forward-only and reverse-only failures. It also checks occupied homes, camp and bank bounds, and a Para follower 9.90 m from a Rex where 10.71 m is required. The existing 24 m rule applies to leaders only.

The trial can miss an open site between samples or a usable heading. It preserves the current spacing rules and favors a missing animal over an unchecked spawn. Real collision, placement rate, frame cost and any decision to ship that tradeoff remain unverified. The unmodified gameplay method still has the exhaustion behavior below.

Run `python -B Tools/Ecosystem/SpawnReview/review.py` from the Unity project. The saved results cover the four local GaitChecks traces with spawn rows at 03:33:57, 03:39:16, 03:43:01 and 03:45:16 UTC on December 14. Earlier traces without positions are excluded. GaitCheck records unsorted post-deployment positions before staging. It records neither leader identity nor placement attempts, seed, heading or subsequent route. Build revision is not encoded in those rows. The current session manager matches 04f8297.

| Species | Per night | South / north across four | Closest yard edge (m) | Closest hatch lane (m) |
|---|---:|---:|---:|---:|
| Raptor | 3 | 4 / 8 | 34.54 | 52.66 |
| Iguanodon | 1 | 2 / 2 | 35.00 | 61.25 |
| Parasaurolophus | 3 | 6 / 6 | 29.12 | 58.86 |
| T. rex | 1 | 1 / 3 | 84.69 | 107.20 |
| Compy | 5 | 10 / 10 | 65.39 | 95.58 |
| Pachy | 2 | 4 / 4 | 30.00 | 43.14 |

All four rosters were complete. Each species appeared on both banks across runs. Only Raptors and Pachys covered all four quadrants. Group members share a home, so these are at most eight independent home draws per run before crowding constraints. No conclusion about long-run balance follows from four snapshots.

## Separation

PrototypeSessionManager.SpawnForest tests homes against all earlier animals at 24 m horizontally. Followers sample a square extending 10 m per axis around their home. They use max(2 m, 0.51 × combined fitted lengths) against every prior animal. The closest observed cross-species gap was 24.19 m. The example in results.txt illustrates how the rules permit 14 m even on terrain passing the normal gate. It does not establish that Unity would accept that exact pose.

No observed within-group spacing failures. All 12 Para pairs were within the 15 m group response radius. Six of 40 Compy pairs exceeded it across three runs, up to 19.21 m. Each Compy group still had a possible central peer. AlertGroup also checks availability, distance to the player and independent sight for attacks. Neither isolation nor guaranteed recruitment follows from pair spacing. Pachys spawn together but do not participate in AlertGroup.

## Camp exposure

The lattice reads serialized NorthTerrain and SouthTerrain triangle indices and vertices in identity transforms, using the most permissive incident normal at edges. Distances are horizontal to the saved Camp yard rectangle and nearest of four PrototypeDeliveryBay.Pod hatch lanes. The spawn exclusion is 35 m from world origin. No logged animal began within one maximum 21 m ordinary roam goal of the yard or within the maximum 33 m white-light sight range of a hatch.

Of 10,567 southern home coordinates clearing radius and terrain normal, 329 are within 21 m of the yard and 44 within 33 m of a hatch. The nearest possible follower is 25.33 m from a hatch under these filters. Standing lamp-off range is 11.44 m. Wildlife chooses 6–21 m roam goals without a camp exclusion. Subsequent entry is possible. Road footprint overlap counts are geometric only. Other colliders, capsule clearance, prior animals, forward and reverse strides, direction, fog and line of sight can reject these opportunities. These counts are neither spawn probabilities nor measured approaches.

## Exhaustion

No logged XZ matched an authored fallback. All eight fallback points lie over flat terrain with roots 5–15 cm above it. After 120 unsuccessful tries the first member spawns there without any normal clearance, separation or stride checks. Five pairs of fallback points are closer than 24 m, including a Raptor and Para at 10.37 m. A failed follower is omitted. If either main hunt array is empty, the separate legacy branch spawns only three small and one large target.

For a future host check, log seed, group, member, attempt count, rejection reason, fallback and omission. Force exhaustion in isolation and check occupied fallback points. Record minimum yard distance over time before deciding whether gameplay needs a camp buffer. Confirm whether 24 m is intended for homes only before changing follower spacing.
