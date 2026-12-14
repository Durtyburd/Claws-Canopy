"""Offline comparison only. Run from the repository root with python -B Tools/Controls/exit_footprint.py.

Keep the actual exit decision as a prerequisite. A side check can only veto.
The terrain fixture records C,+X,-X,+Z,-Z at the proposed feet before dispatch.
The flat fixture records no rim rays. Its clear deck estimates use MakeFloor
and Stage in TruckExitCheck.cs. No water level, material or collider-name rule.
"""
import argparse
import contextlib
import io
import json
import math
from pathlib import Path

if __package__:
    from . import verify_truck_exit as flat, verify_truck_exit_terrain as terrain
else:
    import verify_truck_exit as flat
    import verify_truck_exit_terrain as terrain


R = .30
MIN_Y = .707107  # TryDriverExit
OFFSETS = ((R, 0), (-R, 0), (0, R), (0, -R))


def supports(center, rim):
    """Height difference at one radius on a 45 degree plane is at most R.

    Count only the first observed surface. Do not skip an unsuitable hit to
    find a lower one. A sample still says nothing about gaps between rays.
    """
    return (rim["hit"] and not rim["body"] and not rim["controller"]
            and rim["normal"]["y"] >= MIN_Y
            and abs(rim["point"]["y"] - center["point"]["y"]) <= R + 1e-5)


def policies(bits):
    xp, xm, zp, zm = bits
    return (xp and xm, (xp and xm) or (zp and zm),
            sum(bits) >= 3, all(bits))


def measure(a):
    if "rims" in a:
        # Reconstruct pre-rim eligibility so the rejected rail still participates.
        first = a["first"]
        if (not first["hit"] or first["body"] or first["controller"] or first["normal"]["y"] < MIN_Y
                or first["point"]["y"] > a["legacyStart"]["y"] or a["overlaps"]):
            return None
        return tuple(supports(first, s) for s in a["rims"])
    if not a["allowed"]:
        return None
    first = a["first"]
    center, *rim = a["footprint"]
    if (len(rim) != 4 or not center["hit"] or first["path"] != center["path"]
            or abs(first["point"]["y"] - center["point"]["y"]) > .002):
        raise ValueError(f"{a['name']} has no comparable center and four rim samples")
    return tuple(supports(first, s) for s in rim)


def deck_estimate(trial):
    # Only successful, unobstructed cases can change. The ledge and blockers
    # are already refusals. Neither the rotated probe nor seat is a foot sample.
    if trial["samples"][0]["attached"]:
        return None
    p = trial["landing"]
    if trial["scenario"] != "clear" or not p["deckHit"]:
        raise ValueError("unexpected accepted flat setup")
    x, _, z = flat.vector(p["feet"])
    return tuple(abs(x+dx) <= 16 and abs(z+dz) <= 16 for dx, dz in OFFSETS)


def rail(angle, offset, width=.31):
    """Ideal straight strip with no nearby support, angle is normal azimuth."""
    nx, nz = math.cos(angle), math.sin(angle)
    return tuple(abs(x*nx + z*nz - offset) <= width/2 for x, z in OFFSETS)


def compare(world, controls):
    if world["schema"] not in (2, 3) or controls["schema"] != 2:
        raise ValueError("expected raised-ray terrain and sixteen-case flat captures")
    with contextlib.redirect_stdout(io.StringIO()):
        if terrain.verify(world):
            raise ValueError("inconsistent terrain dispatch")
    flat.verify(controls)
    if not all(flat.grade(t)[0] for t in controls["trials"]):
        raise ValueError("unexpected flat outcomes")
    print("Rim order +X -X +Z -Z. Policies X pair | either pair | 3+ | all 4")
    for label, rows in [
        ("terrain pre-rim eligibility " + world["run"], [(a["name"], measure(a)) for a in world["attempts"]]),
        ("flat estimated, no rim rays " + controls["run"],
         [(f"{t['floor']} {t['scenario']} {t['roll']}", deck_estimate(t)) for t in controls["trials"]]),
    ]:
        print(label)
        for name, bits in rows:
            if bits is None:
                print(f"  {name:22} refused before side check")
            else:
                print(f"  {name:22} {''.join('+' if b else '-' for b in bits)}",
                      *("pass" if p else "veto" for p in policies(bits)))
        accepted = [policies(b) for _, b in rows if b is not None]
        print("  accepted before", len(accepted), "after", *map(sum, zip(*accepted)))
    strips = [policies(rail(math.radians(deg), mm/1000))
              for deg in range(180) for mm in range(-155, 156)]
    print("Synthetic 0.31 m strips passing out of", len(strips), *map(sum, zip(*strips)))


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    base = Path("Builds/CrewPreview")
    cli.add_argument("--terrain", type=Path, default=base/"TruckExitTerrainChecks/result.json")
    cli.add_argument("--flat", type=Path, default=base/"TruckExitChecks/result.json")
    args = cli.parse_args()
    try:
        compare(*(json.loads(path.read_text(encoding="utf-8-sig")) for path in (args.terrain, args.flat)))
    except (OSError, ValueError, TypeError, KeyError, IndexError) as exc:
        raise SystemExit(f"Cannot compare captures: {exc}")
