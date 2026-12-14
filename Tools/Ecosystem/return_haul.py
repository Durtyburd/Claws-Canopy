"""python -B Tools/Ecosystem/return_haul.py <ReturnHaulChecks/run>
Exit 0 for delivery evidence, 1 for an adverse trial, 2 for invalid capture.
Review PNGs and sampled intersections independently. No client interaction test.
"""
import csv
import json
import math
import sys
from itertools import groupby
from pathlib import Path


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def finite(value):
    value = float(value)
    require(math.isfinite(value), "nonfinite measurement")
    return value


def check_launch_text(report):
    """Only pre-versioned archives used the plural for a single specimen."""
    if "launchTextVersion" not in report:
        require(report["first"] == "Launched 1 specimens", "invalid legacy launch text")
        print("Legacy replay: unversioned singular-count receipt used plural wording.")
        return
    version = report["launchTextVersion"]
    require(type(version) is int and version == 2, "invalid launchTextVersion")
    require(report["first"] == "Launched 1 specimen", "invalid single-specimen launch text")


def verify(folder):
    r = json.loads((folder / "result.json").read_text(encoding="utf-8-sig"))
    outcome = r["outcome"]
    require(r["complete"] and not r["error"] and outcome and r["run"] == folder.name
            and (folder / "result.txt").read_text(encoding="utf-8-sig").strip() == "PASS capture only " + outcome,
            "missing completion or folder mismatch")
    with (folder / "motion.csv").open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream, quoting=csv.QUOTE_NONE))
    require(len(rows) == r["ticks"] > 0 and r["netId"] > 0 and r["cargoId"], "count or ID")
    states = ("brake", "grounded", "attached", "owned", "secured", "frozen")
    strings = {"phase", "id", "truckOther", "loadOther", "status"}
    problems = set()
    for tick, row in enumerate(rows, 1):
        for k, v in row.items():
            require(k and v is not None, "malformed row")
            if k in states:
                require(v in ("True", "False"), "invalid boolean")
                row[k] = v == "True"
            elif k not in strings:
                row[k] = finite(v)
        require(row["tick"] == tick and row["id"] == r["cargoId"] and row["net"] == r["netId"],
                f"identity or tick mismatch at {tick}")
        if tick > 1:
            require(abs(row["time"] - rows[tick-2]["time"] - .02) <= .00011, "time gap")
        if (row["cash"], row["quota"]) != (r["cash"], r["quota"]):
            problems.add("prelaunch balance")
        if row["speed"] > 5 or not (0 <= row["gas"] <= 1 and abs(row["steer"]) <= 1):
            problems.add("speed or control")
        secured = row["phase"] in ("bed", "drive")
        attached = secured or row["phase"] == "reel"
        if (row["attached"], row["owned"], row["secured"], row["count"], row["frozen"], row["partsFrozen"]) != (
                attached, attached, secured, int(secured), secured, r["parts"] if secured else 0):
            problems.add("transport state " + row["phase"])
    phases = [(name, list(group)) for name, group in groupby(rows, key=lambda x: x["phase"])]
    order = ["pickup", "reel", "bed", "drive", "release", "clear"]
    require([k for k, _ in phases] == order[:len(phases)], "phase order")
    groups = dict(phases)
    require(len(groups["pickup"]) == 1 and len(groups.get("reel", [])) == r["reelTicks"], "pickup/reel count")
    print(outcome, r["detail"], r["scope"])
    for phase, seq in phases:
        print(phase, len(seq), "end XZ", round(seq[-1]["x"], 2), round(seq[-1]["z"], 2),
              "max speed", round(max(a["speed"] for a in seq), 3),
              "ungrounded", sum(not a["grounded"] for a in seq),
              "peak joint gap", round(max(a["jointGap"] for a in seq), 4),
              "contact callbacks", sum(a["truckContacts"] for a in seq), sum(a["loadContacts"] for a in seq))
    photos = r["photos"]
    for p in photos:
        data = (folder / (p["label"] + ".png")).read_bytes()
        require(data.startswith(b"\x89PNG\r\n\x1a\n") and b"IEND" in data[-12:] and
                0 < p["tick"] <= len(rows) and 0 < p["sampled"] <= p["vertices"] and
                0 <= p["belowFloor"] <= p["supported"] <= p["sampled"] and
                0 <= p["insideTruck"] <= p["sampled"], "photo evidence")
        print(p["label"], "below/support, max depth, in truck/sample", p["belowFloor"], p["supported"],
              finite(p["maxDepth"]), p["insideTruck"], p["sampled"])
    if outcome != "delivered-once":
        print("Adverse outcome", sorted(problems), r.get("first"), r.get("second"))
        return 1
    require(not problems, sorted(problems))
    require(len(groups["bed"]) == 25 and len(groups["release"]) == 50 and
            0 < len(groups["drive"]) <= 3000 and 0 < len(groups["clear"]) <= 750 and
            0 < r["reelTicks"] <= 700 and r["parts"] == r["joints"] + 1 > 1, "phase bounds")
    require([p["label"] for p in photos] == ["pickup", "secured", "turn", "camp", "dock", "release", "pad"],
            "missing inspection")
    require(all(r[k] is True for k in ("setup hooked hookClear cableClear secured unloaded loose clear onPad "
            "destroyed credited secondClean duplicateTested").split()), "missing milestone")
    require(r["maxOperatorDrift"] < .05 and r["hookDistance"] <= 4 and r["hookSpeed"] <= 1 and
            3.5 < r["initialCable"] <= 30 and abs(rows[0]["cable"] - r["initialCable"]) < .001 and
            r["secureCable"] <= 3.5 and abs(groups["reel"][-1]["cable"] - r["secureCable"]) < .001 and
            any(a["status"] == "Reeling" for a in groups["reel"]), "hook or reel evidence")
    drive = groups["drive"]
    print("Peak secured COM gap", max(a["slotGap"] for a in drive))
    require([s for s, _ in groupby(a["segment"] for a in drive)] == list(range(1, 12)) and
            all(a["segment"] == 12 for a in groups["clear"]), "route segments")
    for a, x, z, limit in [(rows[0], 20, 40, .25), (drive[-1], 12, 3.5, 1), (rows[-1], 21, 3.5, 1)]:
        require(math.hypot(a["x"]-x, a["z"]-z) <= limit, "stop position")
    for a in (drive[-1], rows[-1]):
        require(a["speed"] < .15 and abs(a["yaw"]-90) <= 15, "stop motion")
    last = rows[-1]
    require(abs(last["rootX"]-11) <= 5 and abs(last["rootZ"]) <= 5 and
            -.5 <= last["rootY"]-.16 < 5, "root outside pad")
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
    print("Verified single delivery", r["cargoId"], "cash and quota increase", amount,
          "contract applied", r["contract"], "review visual evidence separately")
    return 0


if __name__ == "__main__":
    try:
        if len(sys.argv) != 2:
            raise ValueError(__doc__)
        sys.exit(verify(Path(sys.argv[1])))
    except (ValueError, OSError, KeyError, TypeError, csv.Error) as exc:
        print("Invalid capture", exc, file=sys.stderr)
        sys.exit(2)
