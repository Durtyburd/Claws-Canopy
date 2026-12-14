"""Inspect TruckExitTerrainChecks/result.json from -csdev -cs-truck-exit-terrain-check.

Exit 1 for invalid evidence, 2 for inconsistent dispatch, 3 for failed schema 3 outcomes.
Neither the scenario name nor an accepted exit establishes safe footing.
"""
import argparse
import json
import math
from pathlib import Path


SURVEYS = [
    ("deck", 65, .14520, 70, 0),
    ("inside-rail", 62.40, .14520, 70, 0),
    ("rail-top", 62.06, .14520, 70, 0),
    ("ridge-up", 20, 1.64152, 144, 90),
    ("ridge-down", 20, 1.64152, 144, 270),
    ("bank-down", -23.6, -1.24071, 65.4, 0),
    ("bank-across", -26, -1.89376, 67.4, 270),
]


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def vector(v, axes="xyz"):
    values = tuple(v[k] for k in axes)
    require(all(map(math.isfinite, values)), "nonfinite vector")
    return values


def near(a, b):
    return math.dist(a, b) <= .002


def surface(s, origin, reach):
    if not s["hit"]:
        return "miss"
    x, y, z = vector(s["point"])
    n = vector(s["normal"])
    require(s["path"] and abs(math.hypot(*n) - 1) < .002, "surface identity/normal")
    require(near((x, z), origin[::2]) and -.002 <= origin[1]-y <= reach+.002, "ray geometry")
    return f"{s['path']} y={y:.3f} ny={n[1]:.3f}"


def rail_top(s, lo, hi):
    if not s["hit"] or not s["rail"]:
        return False
    x, y, z = vector(s["point"])
    return (lo[0] <= x <= hi[0] and lo[2] <= z <= hi[2] and
            abs(y-hi[1]) <= .002 and s["normal"]["y"] > .999)


def footprint(samples, feet):
    x, y, z = feet
    require(len(samples) == 5, "incomplete footprint")
    gaps = []
    for s, (dx, dz) in zip(samples, [(0, 0), (.30, 0), (-.30, 0), (0, .30), (0, -.30)]):
        surface(s, (x+dx, y+.35, z+dz), 12)
        gaps.append(f"{y-s['point']['y']:+.3f}" if s["hit"] else "miss")
    return "/".join(gaps)


def rim_support(a, origin, projected):
    count = 4 if projected else 0
    require(len(a["rimStarts"]) == len(a["rims"]) == count, "missing raw rim rays")
    supported = []
    for start, rim, (dx, dz) in zip(a["rimStarts"], a["rims"], ((.3, 0), (-.3, 0), (0, .3), (0, -.3))):
        pos = vector(start)
        require(near(pos, (origin[0]+dx, origin[1], origin[2]+dz)), "rim origin")
        desc = surface(rim, pos, 4.8)
        ok = (a["first"]["hit"] and rim["hit"] and not rim["body"] and not rim["controller"]
              and rim["normal"]["y"] >= .707107
              and abs(rim["point"]["y"]-a["first"]["point"]["y"]) <= .30001)
        supported.append(ok)
        print(f"  rim {dx:+.2f},{dz:+.2f} {desc} support={ok}")
    return bool(count) and all(supported)


def outcome(a, lo, hi):
    name = a["name"]
    release = name in ("deck", "ridge-up", "ridge-down", "bank-down")
    if name == "rail-top":
        if not rail_top(a["first"], lo, hi):
            return "unconfirmed rail hit"
        if a["overlaps"] or not near(vector(a["returned"]), tuple(
                p+d for p, d in zip(vector(a["first"]["point"]), (0, .1, 0)))):
            return "rail rejection before rim checks"
    if a["allowed"] != release:
        return "unexpected decision"
    if any(not r["alive"] or r["attached"] != (not release) or r["driven"] != (not release)
           or r["enabled"] != release for r in a["after"]):
        return "unexpected driver/controller state"
    last = a["after"][-1]
    if release and (not last["grounded"] or last["overlaps"]):
        return "final footing"
    return "PASS"


def inspect(a, spec, step, lo, hi, schema):
    name, x, y, z, yaw = spec
    require(a["name"] == name and near(vector(a["survey"]), (x, y, z)) and
            a["yaw"] == yaw and near(vector(a["localExit"]), (-3.4, .4, 1)), "survey/anchor")
    pre, post = a["settling"], a["after"]
    start = pre[0]["time"]
    require(near(vector(pre[0]["root"])[::2], (x, z)), "staged XZ")
    for rows, ticks, offset in [(pre, [0, 25, 50], 0), (post, [0, 1, 5, 25, 50], 50)]:
        require([r["tick"] for r in rows] == ticks, "sample ticks")
        for r in rows:
            require(abs(r["time"]-start-(offset+r["tick"])*step) < .002, "physics timing")
            require(r["dynamicBody"] and abs(math.hypot(*vector(r["rotation"], "xyzw"))-1) < .002,
                    "truck state")
            for key in ("root", "velocity", "angular", "localFeet"):
                vector(r[key])
            require(all(math.isfinite(r[k]) for k in ("boxMin", "wheelMin")), "bounds")
            require(isinstance(r["penetration"], list) and isinstance(r["overlaps"], list), "contacts")
            feet = vector(r["feet"])
            require(abs(r["waterGap"]-feet[1]-.62) < .002, "water reference")
            footprint(r["footprint"], feet)
            if rows is pre:
                require(r["attached"] and r["driven"] and not r["enabled"] and r["alive"], "driver")

    settled = pre[-1]
    qx, qy, qz, qw = vector(settled["rotation"], "xyzw")
    fx, fy, fz = vector(a["projected"])
    require(near((fx, fy, fz), (2*(qx*qz+qw*qy), 0, 1-2*(qx*qx+qy*qy))), "forward projection")
    length = math.hypot(fx, fz)
    origin = vector(a["rayStart"])
    first = a["first"]
    old = vector(a["legacyStart"]) if schema >= 2 else origin
    limit = min(settled["boxMin"], settled["wheelMin"])+1.25
    if length >= .1:
        rx, _, rz = vector(settled["root"])
        require(near(old, (rx+(fx-3.4*fz)/length, limit, rz+(fz+3.4*fx)/length)), "legacy ray origin")
        if schema >= 2:
            require(near(origin, (old[0], limit+2, old[2])), "raised ray origin")
    else:
        require(not first["hit"] and not a["reference"]["hit"], "vertical forward ray")
    hit = surface(first, origin, 4.5 if schema >= 2 else 2.5)
    high = surface(a["reference"], (old[0], old[1]+4, old[2]), 12)
    candidate = (0, 0, 0)
    valid_floor = False
    gaps = "none"
    if first["hit"]:
        hx, hy, hz = vector(first["point"])
        candidate = hx, hy+.1, hz
        gaps = footprint(a["footprint"], candidate)
        valid_floor = not first["body"] and not first["controller"] and first["normal"]["y"] >= .707107
        if schema >= 2:
            valid_floor = valid_floor and hy <= limit
    else:
        require(not a["footprint"] and not a["overlaps"], "unexpected candidate")
    returned = vector(a["returned"])
    expected = valid_floor and not a["overlaps"]
    if schema == 3:
        print(f"{name} raw first hits")
        rims_ok = rim_support(a, origin, length >= .1)
        expected = expected and rims_ok
    landed = post[0]
    allowed = a["allowed"]
    consistent = (expected == allowed and near(returned, candidate if valid_floor else (0, 0, 0))
                  and landed["attached"] == landed["driven"] == (not allowed)
                  and landed["enabled"] == allowed and landed["alive"]
                  and (not allowed or near(vector(landed["feet"]), returned)))
    print(f"{name}  TryDriverExit={allowed}  attached={landed['attached']}  consistent={consistent}")
    for r in pre:
        drift = math.dist(vector(r["root"])[::2], (x, z))
        print(f"  settle {r['tick']} drift={drift:.3f}m speed={math.hypot(*vector(r['velocity'])):.3f}m/s"
              f" penetrations={len(r['penetration'])}")
    print(f"  ray {origin} -> {hit} | higher reference {high}")
    if schema >= 2:
        legacy = surface(a["legacyFirst"], old, 2.5)
        print(f"  legacy only {old} -> {legacy} capsule={a['legacyOverlaps']}")
        if first["hit"] and hy > limit:
            print(f"  first surface exceeds upper limit by {hy-limit:.3f}m")
    if a["reference"]["hit"] and a["reference"]["point"]["y"] > old[1]:
        print(f"  reference surface {a['reference']['point']['y']-old[1]:.3f}m above legacy origin")
    print(f"  capsule={a['overlaps']}  candidate gaps C/+X/-X/+Z/-Z (m) {gaps}")
    if rail_top(first, lo, hi):
        print("  confirmed west rail top first hit")
    elif name == "rail-top":
        print("  MISS west rail top, no rail-top outcome attributed")
    for r in post:
        feet = vector(r["feet"])
        if r["attached"]:
            print(f"  +{r['tick']} seated, truck penetrations={len(r['penetration'])}")
            continue
        water = f" water gap={r['waterGap']:+.3f}m" if abs(feet[0]) <= 150 and abs(feet[2]-70) <= 8 else ""
        center = r["footprint"][0]
        print(f"  +{r['tick']} grounded={r['grounded']} feet={feet} gaps={footprint(r['footprint'], feet)}"
              f" center={center['path'] if center['hit'] else 'miss'} railTop={rail_top(center, lo, hi)}"
              f" overlaps={r['overlaps']}{water}")
    return consistent


def verify(report):
    require(report["schema"] in (1, 2, 3) and report["run"] and report["complete"], report["detail"])
    require(report["solo"] and report["slotless"] and not report["listening"] and
            report["scene"] == "LoggingForestBlockout", "host or scene")
    lo, hi = vector(report["railMin"]), vector(report["railMax"])
    require(near((lo[0], lo[2]), (58.505, 59.65)) and near(hi, (58.815, 1.25520, 80.35)), "rail bounds")
    step = report["step"]
    require(0 < step < 1 and len(report["attempts"]) == len(SURVEYS), "timestep or case count")
    results = []
    for a, spec in zip(report["attempts"], SURVEYS):
        try:
            results.append(inspect(a, spec, step, lo, hi, report["schema"]))
        except (ValueError, KeyError, TypeError, IndexError) as error:
            raise ValueError(f"{spec[0]} {error}") from error
    print("CAPTURE VALID", report["run"], "dispatch consistent", sum(results), "/", len(results))
    if report["schema"] == 3:
        grades = [outcome(a, lo, hi) for a in report["attempts"]]
        for (name, *_), grade in zip(SURVEYS, grades):
            print("OUTCOME", name, grade)
        if all(results) and any(g != "PASS" for g in grades):
            return 3
    return 0 if all(results) else 2


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("result", type=Path)
    try:
        raise SystemExit(verify(json.loads(parser.parse_args().result.read_text(encoding="utf-8-sig"))))
    except (OSError, ValueError, KeyError, TypeError, IndexError) as error:
        raise SystemExit(f"INVALID CAPTURE {error}")
