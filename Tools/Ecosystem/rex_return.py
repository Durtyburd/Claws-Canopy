"""Audit RexReturnChecks/<run>. 0 delivered with junction evidence, 1 observed
setup or transport problem, 2 invalid evidence. Visual review remains separate.
"""
import csv
from itertools import groupby
import json
import math
from pathlib import Path
import sys

from return_haul import check_launch_text, finite, require


def point(v):
    return tuple(finite(v[k]) for k in "xyz")


def verify(folder):
    r, tow = [json.loads((folder / f"{key}.json").read_text(encoding="utf-8-sig"))
              for key in ("result", "tow")]
    outcome = r["outcome"]
    require(r["run"] == folder.name and r["complete"] and not r["error"] and outcome and
            (folder / "result.txt").read_text(encoding="utf-8-sig").strip() == "PASS capture only " + outcome,
            "incomplete run or folder mismatch")
    with (folder / "motion.csv").open(encoding="utf-8-sig", newline="") as f:
        rows = list(csv.DictReader(f, quoting=csv.QUOTE_NONE))
    require(len(rows) == r["ticks"] > 0 and r["netId"] > 0 and r["cargoId"] and
            r["parts"] == 15 and r["joints"] == 14, "identity or rig")
    issues = set()
    for i, row in enumerate(rows, 1):
        for key, v in row.items():
            require(key and v is not None, "malformed row")
            if key in ("brake", "grounded", "attached", "owned", "secured", "frozen"):
                require(v in ("True", "False"), key)
                row[key] = v == "True"
            elif key not in ("phase", "id", "status", "truckOther", "loadOther"):
                row[key] = finite(v)
        require(row["tick"] == i and row["net"] == r["netId"] and row["id"] == r["cargoId"], "ID or tick")
        if i > 1:
            require(abs(row["time"] - rows[i-2]["time"] - .02) <= .00011, "missing step")
        lag = math.hypot(row["x"] - row["comX"], row["z"] - row["comZ"])
        require(abs(lag - row["lag"]) < .0001 and abs(lag - 9.5 - row["extension"]) < .0001
                and row["routeOffset"] >= 0 and all(row["min"+k] <= row["max"+k] for k in "XYZ"),
                "tow geometry")
        phase = row["phase"]
        secured = phase in ("tow", "drive")
        hooked = secured or phase == "reel"
        if (row["attached"], row["owned"], row["secured"], row["count"], row["frozen"], row["partsFrozen"]) != (
                hooked, hooked, secured, int(secured), False, 0):
            issues.add("dynamic state " + phase)
        if (row["cash"], row["quota"]) != (r["cash"], r["quota"]):
            issues.add("prelaunch credit")
        if row["speed"] > 5 or not (0 <= row["gas"] <= 1 and abs(row["steer"]) <= 1):
            issues.add("speed or input")
    phases = [(name, list(seq)) for name, seq in groupby(rows, lambda a: a["phase"])]
    order = ["pickup", "reel", "tow", "drive", "release"]
    require([p for p, _ in phases] == order[:len(phases)], "phase order")
    groups = dict(phases)
    require(len(groups["pickup"]) == 1 and len(groups.get("reel", [])) == r["reelTicks"], "pickup/reel count")
    print(outcome, r["detail"], r["scope"])
    print("setup", r["setup"], "pickup overlaps", tow["overlapPairs"], "junction", tow["routeComplete"],
          "dock", tow["docked"], "truck clear at dock", tow["dockClear"], "released", r["unloaded"],
          "loose root on pad", r["onPad"], "credit", r["credited"])
    for phase, seq in phases:
        a = seq[-1]
        print(phase, len(seq), "end truck XZ", a["x"], a["z"], "root", a["rootX"], a["rootY"], a["rootZ"],
              "max lag", max(b["lag"] for b in seq), "max joint gap", max(b["jointGap"] for b in seq),
              "ungrounded", sum(not b["grounded"] for b in seq),
              "load contacts", sum(b["loadContacts"] for b in seq))
    if "drive" in groups:
        print("COM distance to closest route segment, peak after tension",
              max((a["routeOffset"] for a in groups["drive"] if a["extension"] > 0), default=None))
    tick = tow["campTick"]
    if tick:
        require(1 <= tick <= len(rows), "junction sample missing")
        a = rows[tick-1]
        require(a["phase"] == "drive" and a["z"] <= 12 and abs(a["maxZ"]-tow["campHullNorth"]) < .001
                and finite(tow["campSkinSouth"]) <= finite(tow["campSkinNorth"]), "camp evidence")
        north = max(tow["campSkinNorth"], a["maxZ"])
        print("camp tick", tick, "northern extent", north)
        require(tow["routeComplete"] == (north < 33.5), "junction clearance")
    else:
        require(not tow["routeComplete"], "missing camp evidence")
    for photo in r["photos"]:
        data = (folder / (photo["label"] + ".png")).read_bytes()
        require(data.startswith(b"\x89PNG\r\n\x1a\n") and b"IEND" in data[-12:] and
                0 < photo["tick"] <= len(rows) and 0 < photo["sampled"] <= photo["vertices"] and
                0 <= photo["belowFloor"] <= photo["supported"] <= photo["sampled"] and
                0 <= photo["insideTruck"] <= photo["sampled"], "invalid photo")
        print(photo["label"], "below/support", photo["belowFloor"], photo["supported"],
              "depth", finite(photo["maxDepth"]), "in or touching truck/sample", photo["insideTruck"], photo["sampled"])
    if outcome != "delivered-once":
        print("Observed outcome", sorted(issues), r.get("first"), r.get("second"))
        return 1
    require(not issues, sorted(issues))
    require(all(r[k] is True for k in ("setup hooked hookClear cableClear secured unloaded loose clear onPad "
            "destroyed credited secondClean duplicateTested").split()) and tow["overlapPairs"] == 0 and
            tow["docked"] and tow["dockClear"] and tow["releaseContinuous"], "missing milestone")
    require(0 < r["reelTicks"] <= 700 and len(groups["tow"]) == 25 and len(groups["release"]) == 100 and
            r["maxOperatorDrift"] < .05 and r["hookDistance"] <= 4 and r["hookSpeed"] <= 1 and
            3.5 < r["initialCable"] <= 30 and abs(rows[0]["cable"]-r["initialCable"]) < .001 and
            r["secureCable"] <= 3.5 and abs(groups["reel"][-1]["cable"]-r["secureCable"]) < .001 and
            any(a["status"] == "Reeling" for a in groups["reel"]), "hook or reel")
    drive = groups["drive"]
    require(50 <= len(drive) <= 3750 and [s for s, _ in groupby(a["segment"] for a in drive)] == list(range(1, 16))
            and any(a["extension"] > 0 for a in drive) and
            all(a["brake"] and a["speed"] < .15 for a in drive[-50:]), "route or stop")
    dock = drive[-1]
    require(math.hypot(rows[0]["x"]-20, rows[0]["z"]-40) <= .25 and
            math.hypot(dock["x"]-21, dock["z"]+4) <= 1 and abs(dock["yaw"]-122) <= 15, "truck poses")
    require(math.dist(point(r["releaseTarget"]), point(r["released"])) < .001, "release moved root")
    a = rows[-1]
    require(a["speed"] < .15 and abs(a["rootX"]-11) <= 5 and abs(a["rootZ"]) <= 5 and
            -.5 <= a["rootY"]-.16 < 5 and math.dist(point(r["settled"]), [a["root"+k] for k in "XYZ"]) < .001,
            "loose launch root")
    require([p["label"] for p in r["photos"]] == ["pickup", "secured", "turn", "camp", "dock", "release", "pad"],
            "missing inspection")
    amount = r["value"] + (r["value"] * r["bonusPercent"] // 100 if r["contract"] else 0)
    check_launch_text(r)
    require(amount == r["expected"] > 0 and
            r["second"] == "Place a loose carcass or fallen crewmate on the pad" and
            r["duplicateAccepted"] is False, "credit or repeat")
    require(0 < finite(r["firstLock"]) == finite(r["secondLock"]) and
            finite(r["secondTime"]) - r["firstLock"] >= 4 and 4 <= finite(r["realDelay"]) <= 5, "lockout")
    for stage in ("first", "second", "final"):
        require(r[stage+"Cash"] == r["cash"] + amount and r[stage+"Quota"] == r["quota"] + amount,
                stage + " balance")
    print("Verified single delivery", r["cargoId"], amount, "review skin separately")
    return 0 if tow["routeComplete"] else 1


if __name__ == "__main__":
    try:
        require(len(sys.argv) == 2, __doc__)
        sys.exit(verify(Path(sys.argv[1])))
    except (ValueError, OSError, KeyError, TypeError, csv.Error) as exc:
        print("Invalid capture", exc, file=sys.stderr)
        sys.exit(2)
