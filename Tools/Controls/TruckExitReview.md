# Driver exit baseline

The [original Windows development capture](TruckExit-20261214T111111Z.json) began at 2026-12-14 11:11:11.0552351 UTC. The copy matches the 127,159 original bytes (LF), SHA-256 `12c9cc00e728bc61e7333c0ef715ea8201a0f7291ab6301cdb7a5379794ae705`. Run `python -B Tools/Controls/verify_truck_exit.py Tools/Controls/TruckExit-20261214T111111Z.json` from the repository root. Ten complete captures include a reproducible fall through a thin mesh.

The local host used the actual driver exit method, a frozen truck, no save slot and no remote clients. Each pair used the same wheel-inclusive support height. The numbers below are the player's foot height in metres relative to the deck immediately after the attempt and after 25 physics steps (0.5 s). Retained drivers remain at the seat.

| Roll and obstruction | Thin mesh | Solid box |
|---|---|---|
| Upright, clear | +0.40 → +0.08, grounded | +0.40 → +0.08, grounded |
| +90°, driver side down | −1.89 → −5.29, falling | +1.03 → +1.03, retained |
| −90°, driver side up | +4.91 → +2.31, airborne | +4.91 → +1.51, airborne |
| Inverted | +1.80 → +0.08, grounded | +1.80 → +0.08, grounded |
| Upright, obstruction | +0.71 → +0.71, retained | +0.71 → +0.71, retained |

At +90° the wheel proxies held the root 1.51 m above the deck. The authored local X offset of −3.4 m rotated downward. Both the original probe and the standing controller capsule fit completely below the thin surface. Neither reported an overlap. The ground ray from the proposed feet missed. The controller still reported grounded at tick zero, then false from tick one. A blocked solid exit and an unblocked mesh fall therefore occurred at the same nominal point. The difference in fall distances at −90° also coincided with different initial grounded flags.

## Review criteria

Use truck heading for the horizontal offset and select supported ground before committing driver state. Check standing height and radius even if the player previously crouched. A clear volume alone cannot prove support. Test the driven state, controller, actual feet, ground and occupancy independently of the old probe. Preserve the blocked driver's ability to retry. Keep forced removal separate from voluntary exit. The flat fixture does not measure moving trucks, slopes, water travel, guest replication or forced placement.

## Fixed outcomes

The Windows capture at 2026-12-14 11:14:10.4422871 UTC passed all 16 cases. Its SHA-256 was `df50547d1ec663a1b1a2d06ab8c277b972093a0819dbcbd137882e296b065716` at verification. The build output path is reused by later runs.

Run `python -B Tools/Controls/verify_truck_exit.py Builds/CrewPreview/TruckExitChecks/result.json --require-safe`. The verifier reports capture validity separately. With this option an invalid capture exits 1 and a legacy or unsafe result exits 2.

On both floors, the four clear rolls placed feet at the upright driver-side offset (−3.4, +0.10, +1) relative to the floor under the root. All eight settled at +0.08 m and were grounded by tick 25. Upright obstruction, rolled obstruction, rolled low headroom and missing ground under the rolled candidate all retained the driver on both floors. Immediate grounded flags and the old probe did not influence grading. Replaying the two original +90° trajectories with matching sample times in memory failed both outcome checks while retaining a valid capture.

The reverse-exit harness exercises the actual player exit, truck placement and cooldown with scripted collision queries. The disconnect harness stubs placement and checks forced cleanup. Neither substitutes for the Windows collision capture.
