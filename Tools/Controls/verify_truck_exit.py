"""Read a Windows -csdev -cs-truck-exit-check capture. No game processes started.

python -B Tools/Controls/verify_truck_exit.py PATH/TruckExitChecks/result.json
By default exit 0 means complete evidence. --require-safe also requires all
16 current outcomes to pass. Exit 1 means invalid capture, 2 means unsafe or legacy.
"""
import argparse
import json
import math
from pathlib import Path
import sys


def require(ok, why):
    if not ok:
        raise ValueError(why)


def vector(value, keys="xyz"):
    result = tuple(value[k] for k in keys)
    require(all(math.isfinite(n) for n in result), "nonfinite vector")
    return result


def near(a, b, label, tolerance=.002):
    require(math.dist(a, b) <= tolerance, f"{label}: {a} vs {b}")


def point(root, angle, local):
    x, y, z = local
    c, s = math.cos(angle), math.sin(angle)
    return root[0]+x*c-y*s, root[1]+x*s+y*c, root[2]+z


def inspect_pose(p, root, angle, deck):
    feet = vector(p["feet"])
    near(point(root, angle, vector(p["localFeet"])), feet, "local feet")
    if p.get("deckHit", True):
        near(vector(p["deckPoint"]), (feet[0], deck, feet[2]), "reference deck")
    near((feet[1]-deck,), (p["deckGap"],), "deck gap")
    near((math.hypot(*vector(p["rotation"], "xyzw")),), (1,), "rotation")
    r, h = p["radius"], p["height"]
    near((r, h), (.30, 1.8), "standing capsule")
    near(vector(p["bottom"]), (feet[0], feet[1]+r, feet[2]), "capsule bottom")
    near(vector(p["top"]), (feet[0], feet[1]+h-r, feet[2]), "capsule top")
    require(math.isfinite(p["time"]) and 0 < p["skin"] < r, "invalid time or skin")
    require(isinstance(p["overlap"], list) and all(isinstance(x, str) for x in p["overlap"]), "overlap")
    for key in ("attached", "enabled", "driven", "alive", "grounded", "belowHit"):
        require(type(p[key]) is bool, key)
    if p["belowHit"]:
        require(p["below"] and vector(p["belowPoint"])[1] <= feet[1]+.101, "ground hit")


def legacy_outcome(t):
    first, *_, last = t["samples"]
    if any(not p["alive"] or p["attached"] != p["driven"] or p["enabled"] == p["attached"]
           or p["attached"] != first["attached"] for p in t["samples"]):
        return "driver/controller state changed unexpectedly"
    if first["attached"]:
        return "blocked, driver retained" if t["probeBlocked"] else "retained despite clear probe"
    if min(p["deckGap"] for p in t["samples"]) < -first["skin"]:
        return "below deck"
    if t["probeBlocked"]:
        return "exited despite obstruction"
    if any(any(not hit.startswith(("Thin deck#", "Solid deck#")) for hit in p["overlap"])
           for p in t["samples"]):
        return "occupied exit"
    if not last["belowHit"]:
        return "no support below"
    if not last["grounded"]:
        return "not grounded by tick 25"
    return "grounded" if first["deckGap"] <= first["skin"] else "raised exit, landed"


def grade(t):
    """Compare actual controller and driver state with the independent landing."""
    landing = vector(t["landing"]["feet"])
    seat = vector(t["driver"]["feet"])
    reject = t["scenario"] != "clear"
    for p in t["samples"]:
        tick = p["tick"]
        if not p["alive"] or p["attached"] != reject or p["driven"] != reject or p["enabled"] == reject:
            return False, f"unexpected driver or controller state at tick {tick}"
        feet = vector(p["feet"])
        if reject:
            if math.dist(feet, seat) > .005:
                return False, f"driver displaced on refusal at tick {tick}"
            continue
        if tick == 0 and math.dist(feet, landing) > .005:
            return False, f"expected supported exit at {landing}, got {feet}"
        if not p["deckHit"] or not p["belowHit"] or p["deckGap"] < 0:
            return False, f"missing support or below deck at tick {tick}"
        if abs(p["belowPoint"]["y"] - p["deckPoint"]["y"]) > .005:
            return False, f"unexpected supporting surface at tick {tick}"
        if any(not hit.startswith(("Thin deck#", "Solid deck#")) for hit in p["overlap"]):
            return False, f"standing capsule occupied at tick {tick}"
        if math.hypot(feet[0]-landing[0], feet[2]-landing[2]) > .005:
            return False, f"horizontal displacement at tick {tick}"
    if reject:
        return True, "refused, driver retained"
    last = t["samples"][-1]
    if not last["grounded"] or last["deckGap"] > .105:
        return False, "not settled by tick 25"
    return True, "supported exit"


def verify(report):
    require(report["complete"] is True, report.get("detail", "incomplete"))
    require(report["solo"] is True and report["slotless"] is True and report["listening"] is False,
            "not a slotless solo host")
    deck, step = report["deck"], report["step"]
    require(report["run"] and deck == 150 and 0 < step < .1, "capture settings")
    schema = report.get("schema", 1)
    require(schema in (1, 2), "unknown report schema")
    expected = {(floor, roll, "clear") for floor in ("mesh", "solid") for roll in (0, 90, -90, 180)}
    expected.update((floor, 0, "blocked") for floor in ("mesh", "solid"))
    if schema == 2:
        expected.update((floor, 90, case) for floor in ("mesh", "solid") for case in ("blocked", "ceiling", "ledge"))
    rows = []
    for t in report["trials"]:
        scenario = t["scenario"] if schema == 2 else ("blocked" if t["obstruction"] else "clear")
        key = t["floor"], t["roll"], scenario
        require(key in expected, f"unexpected or duplicate {key}")
        expected.remove(key)
        angle = math.radians(t["roll"])
        root, exit_point = vector(t["root"]), vector(t["exit"])
        require(t["boxes"] == 2 and t["wheels"] == 4, "unexpected forest truck hull")
        require(all(math.isfinite(t[k]) for k in ("boxSupport", "wheelSupport")), "invalid support")
        # Independent of the fixture's bounds measurement. Chassis bottom 1 m,
        # cab roof 2.2 m, wheel proxy centres at x +/-1.01, y .5 and radius .5.
        support = {0: (-1, 0), 90: (1.3, 1.51), 180: (2.2, 1)}[abs(t["roll"])]
        near((t["boxSupport"], t["wheelSupport"]), support, "scene hull and wheel support", .01)
        near(root, (0, deck+max(t["boxSupport"], t["wheelSupport"]), 0), "frozen support")
        q = vector(t["rotation"], "xyzw")
        near((math.hypot(*q),), (1,), "truck quaternion")
        near((abs(q[2]*math.sin(angle/2)+q[3]*math.cos(angle/2)),), (1,), "truck roll")
        near(vector(t["localExit"]), (-3.4, .4, 1), "forest exit anchor")
        near(point(root, angle, vector(t["localExit"])), exit_point, "world exit")
        for key_y, dy in (("probeBottom", .35), ("probeTop", 1.4)):
            near(vector(t[key_y]), (exit_point[0], exit_point[1]+dy, exit_point[2]), key_y)
        require(abs(t["probeRadius"]-.28)<.001 and type(t["probeBlocked"]) is bool and
                isinstance(t["probeHits"], list), "clearance probe")
        driver, candidate, samples = t["driver"], t["candidate"], t["samples"]
        require([p["tick"] for p in samples] == [0, 1, 5, 25], "missing physics samples")
        poses = [driver, candidate, *samples]
        if schema == 2:
            poses.append(t["landing"])
        for p in poses:
            if schema == 2:
                require(type(p["deckHit"]) is bool, "missing reference surface observation")
            inspect_pose(p, root, angle, deck)
            elapsed = p["time"]-samples[0]["time"]
            near((elapsed,), (max(0, p["tick"])*step,), "fixed step timing")
        require(driver["attached"] and driver["driven"] and driver["alive"] and not driver["enabled"],
                "driver not seated")
        near(vector(driver["localFeet"]), (-.48, .71, .83), "driver seat")
        near(vector(candidate["feet"]), exit_point, "candidate feet")
        if schema == 2:
            landing = t["landing"]
            near(vector(landing["feet"]), (-3.4, deck+.10, 1), "independent landing")
            require(driver["deckHit"] and candidate["deckHit"], "missing deck under driver or legacy probe")
            require(landing["deckHit"] == (scenario != "ledge"), "wrong support at landing")
            require(t["obstruction"] == (scenario in ("blocked", "ceiling")), "wrong blocker state")
            if t["obstruction"]:
                bottom = 1.75 if scenario == "ceiling" else (.3 if t["roll"] == 0 else 0)
                height = .2 if scenario == "ceiling" else 2
                near(vector(t["obstructionMin"]), (-4.1, deck+bottom, .3), "blocker minimum")
                near(vector(t["obstructionMax"]), (-2.7, deck+bottom+height, 1.7), "blocker maximum")
            passed, detail = grade(t)
            result = ("PASS " if passed else "FAIL ") + detail
        else:
            landing = candidate
            result = "LEGACY " + legacy_outcome(t)
        require(any(hit.startswith("Exit obstruction#") for hit in landing["overlap"]) == t["obstruction"],
                "unexpected or missing control obstruction")
        rows.append(f"{key} {result} | hull {t['boxSupport']:.3f} wheels {t['wheelSupport']:.3f} "
                    f"legacy gap {candidate['deckGap']:+.3f} m legacy probe {t['probeHits']} "
                    f"capsule {landing['overlap']} actual {samples[0]['deckGap']:+.3f} "
                    f"final {samples[-1]['deckGap']:+.3f} m")
    require(not expected, f"missing trials {expected}")
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path)
    parser.add_argument("--require-safe", action="store_true")
    args = parser.parse_args()
    try:
        report = json.loads(args.report.read_text(encoding="utf-8-sig"))
        rows = verify(report)
    except (OSError, ValueError, KeyError, TypeError, AttributeError, OverflowError) as exc:
        print("CAPTURE INVALID", exc, file=sys.stderr)
        return 1
    print("CAPTURE VALID", report["run"], len(rows), "cases")
    for row in rows:
        print("OUTCOME", row)
    current = report.get("schema") == 2
    passed = current and all(grade(t)[0] for t in report["trials"])
    print("FIXED OUTCOMES", ("PASS" if passed else "FAIL") if current else "NOT GRADED (legacy)")
    return 2 if args.require_safe and not passed else 0


if __name__ == "__main__":
    sys.exit(main())
