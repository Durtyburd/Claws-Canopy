"""python -B Tools/Ecosystem/player_dock.py <PlayerDockChecks/run>
0 mapped dock and loose root on pad, 1 adverse outcome, 2 invalid evidence.
The truck stays parked. This check does not launch or award credit.
"""
from itertools import groupby
import json
import math
from pathlib import Path
import sys
import csv

from player_return import audit, read_csv, require

ROUTE = [(20, 40), (10, 40), (6.1732, 39.2388), (2.9289, 37.0711),
         (.7612, 33.8268), (0, 30), (0, 12), (.609, 8.9385), (2.3431, 5.8431),
         (4.9385, 4.109), (8, 3.5), (12, 3.5)]


def distance(a, s):
    x, z = ROUTE[s-1]
    dx, dz = ROUTE[s][0]-x, ROUTE[s][1]-z
    t = max(0, min(1, ((a["x"]-x)*dx + (a["z"]-z)*dz)/(dx*dx+dz*dz)))
    return math.hypot(a["x"]-x-t*dx, a["z"]-z-t*dz)


def inside(a):
    return (6 <= a["rootX"] <= 16 and abs(a["rootZ"]) <= 5 and -.34 <= a["rootY"] < 5.16)


def audit_dock(r, motion, inputs, *, delivery=False):
    result = audit(r, motion, inputs, dock=True, delivery=delivery)
    drive = [(a, b) for a, b in zip(motion, inputs) if b["phase"] == "drive"]
    if drive:
        print("Drive samples", len(drive), "last segment", drive[-1][0]["segment"],
              "max track error", max(b["routeError"] for _, b in drive),
              "max speed", max(a["speed"] for a, _ in drive))
    if result:
        return result
    require(len(drive) <= 3000 and [s for s, _ in groupby(a["segment"] for a, b in drive)]
            == list(range(1, 12)), "incomplete route")
    steering = {}
    for a, b in drive:
        require(abs(distance(a, int(a["segment"]))-b["routeError"]) < .001 and
                0 <= b["routeError"] <= 3, "cross-track evidence")
        turn = b["turn"]
        require(turn in (-1, 0, 1) and (b["turnKey"] == "None") == (turn == 0) and
                steering.setdefault(turn, b["turnKey"]) == b["turnKey"], "steering binding")
    require(len(set(steering.values())) == 3, "expected both steering directions and neutral")
    for sign, lower, upper in [(-1, 1, 5), (1, 6, 10)]:
        arc = [(a, b) for a, b in drive if lower <= a["segment"] <= upper]
        require(any(b["turn"] == sign for a, b in arc) and any(a["steer"] == sign for a, b in arc),
                "missing mapped or server turn")
    groups = {p: list(seq) for p, seq in groupby(zip(motion, inputs), key=lambda pair: pair[0]["phase"])}
    stop = groups["brake"][-1][0]
    require(stop["segment"] == 11 and abs(r["dockYaw"]-stop["yaw"]) < .01 and
            math.dist([r["dock"][k] for k in "xyz"], [stop[k] for k in "xyz"]) < .001, "dock record")
    for a, b in groups["brake"][-1:] + groups["exit"] + groups["land"] + groups["unload"] + groups["loose"]:
        require(math.hypot(a["x"]-12, a["z"]-3.5) <= 1 and abs(a["yaw"]-90) <= 15
                and a["speed"] < .15, "dock stop")
    land = groups["land"][-1][1]
    unload = groups["unload"]
    require(land["range"] < 5 and (abs(land["px"]-11) > 5 or abs(land["pz"]) > 5) and
            unload[0][1]["request"] == "Release" and all(b["request"] == "Neutral" for a, b in unload[1:])
            and 1 <= len(unload) <= 50 and unload[-1][1]["revision"] > land["revision"], "release edge")
    require(all(a["secured"] and a["owned"] and a["count"] == 1 for a, _ in unload[:-1]),
            "lost load before release")
    loose = groups["loose"]
    require(len(loose) == 100 and all(b["request"] == "Neutral" for _, b in loose) and
            r["loose"] and (delivery or (not r["first"] and not r["destroyed"])) and not r["duplicateTested"],
            "loose scope")
    for a, b in unload[-1:] + loose:
        require(b["range"] < 5 and b["driver"] == 0 and b["foot"] and b["target"] == 0 and
                b["winchActions"] == 2 and b["actions"] == 2 and b["bodyUses"] == 1 and
                not a["owned"] and not a["secured"] and not a["attached"] and not a["frozen"]
                and a["count"] == a["partsFrozen"] == 0, "loose state or command count")
        margins = [5-abs(a["rootX"]-11), min(a["rootY"]+.34, 5.16-a["rootY"]), 5-abs(a["rootZ"])]
        require(all(abs(b[k+"Margin"]-v) < .0001 for k, v in zip("xyz", margins)), "pad margins")
    for label, row in (("released", unload[-1][0]), ("settled", loose[-1][0])):
        require(math.dist([r[label][k] for k in "xyz"], [row["root"+k] for k in "XYZ"]) < .001, label)
    final = inside(loose[-1][0])
    require(final == r["onPad"] == (delivery or r["outcome"] == "docked-unloaded"), "pad classification")
    print("Loose root eligible ticks", sum(inside(a) for a, b in loose), "of 100, final", final,
          "minimum XYZ margins", [min(b[k+"Margin"] for a, b in loose) for k in "xyz"])
    return 0 if final else 1


def verify(folder):
    r = json.loads((folder / "result.json").read_text(encoding="utf-8-sig"))
    require(r["complete"] and not r["error"] and r["run"] == folder.name and r["outcome"] and
            (folder / "result.txt").read_text(encoding="utf-8-sig").strip() == "PASS capture only " + r["outcome"],
            "incomplete capture or mismatched directory")
    return audit_dock(r, read_csv(folder / "motion.csv"), read_csv(folder / "input.csv"))


if __name__ == "__main__":
    try:
        require(len(sys.argv) == 2, __doc__)
        sys.exit(verify(Path(sys.argv[1])))
    except (ValueError, OSError, KeyError, TypeError, csv.Error) as exc:
        print("Invalid capture", exc, file=sys.stderr)
        sys.exit(2)
