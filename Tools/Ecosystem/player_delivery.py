"""python -B Tools/Ecosystem/player_delivery.py <PlayerDeliveryChecks/run or PlayerLiveDeliveryChecks/run>
0 one paid mapped launch and an empty retry, 1 adverse trial, 2 invalid capture.
"""
import csv
from collections import Counter
from itertools import groupby
import json
import math
from pathlib import Path
import sys

from player_dock import audit_dock, inside
from player_return import read_csv
from return_haul import check_launch_text, finite, require

EMPTY = "Place a loose carcass or fallen crewmate on the pad"
ORDER = ("recab reenter depart stop leave landing " + "face walk pause "*3 +
         "aim launch wait retry confirm").split()


def vector(v):
    return tuple(finite(v[k]) for k in "xyz")


def continuation(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream, quoting=csv.QUOTE_NONE))
    for row in rows:
        for k, v in row.items():
            require(k and v is not None, "incomplete delivery row")
            if k in ("support", "brake", "clear", "offPad", "sameLoose", "absent"):
                require(v in ("True", "False"), k)
                row[k] = v == "True"
            elif k not in ("phase", "request", "key", "turnKey", "hit", "notice", "id"):
                row[k] = finite(v)
    return rows


def audit_delivery(r, d, motion, inputs, rows):
    prefix = audit_dock(r, motion, inputs, delivery=True)
    require(len(rows) == d["samples"], "continuation count")
    time = motion[-1]["time"]
    for i, row in enumerate(rows, r["ticks"]+1):
        require(row["tick"] == i and abs(row["time"]-time-.02) < .00012, "delivery time gap")
        require(row["operator"] == inputs[0]["operator"] and row["truck"] == inputs[0]["truck"],
                "delivery actor identity")
        time = row["time"]
    phases = [(k, list(g)) for k, g in groupby(rows, lambda b: b["phase"])]
    for k, g in phases:
        b = g[-1]
        print(k, len(g), "truck", b["x"], b["z"], "player", b["px"], b["pz"], "hit", b["hit"],
              "actions", b["actions"], "cash", b["cash"], "quota", b["quota"], b["notice"])
    if prefix:
        return 1
    require([k for k, g in phases] == ORDER, "missing or reordered delivery phase")
    groups = dict(phases)
    truck = inputs[0]["truck"]
    keys = {b["request"]: b["key"] for b in inputs if b["phase"] != "exit"}
    require(all(b["key"] == (keys["Use"]+"+"+keys["Brake"] if b["phase"] == "leave" and
                             b["request"] == "Use" else keys[b["request"]]) for b in rows), "changed key map")
    require([b["phase"] for b in rows if b["request"] == "Use"] == ["reenter", "leave", "launch", "retry"],
            "expected four fresh Use requests")
    require(groups["recab"][-1]["support"] and groups["reenter"][-1]["actions"] == 3 and
            groups["reenter"][-1]["driver"] == truck and
            all(b["driver"] == truck for b in groups["depart"] + groups["stop"]) and
            any(b["request"] == "Forward" and b["move"] > 0 for b in groups["depart"]), "re-entry or drive")
    stop = groups["stop"]
    require(len(stop) >= 15 and all(b["brake"] and b["move"] == 0 and b["steer"] == 0
            and b["speed"] < .15 for b in stop[-15:]), "unbraked departure stop")
    require(math.hypot(stop[-1]["x"]-21, stop[-1]["z"]-3.5) <= 1 and abs(stop[-1]["yaw"]-90) <= 15
            and stop[-1]["clear"] and r["clear"], "truck not clear")
    require(groups["leave"][0]["request"] == "Use" and
            all(b["request"] == "Brake" for b in groups["leave"][1:]) and
            groups["leave"][-1]["actions"] == 4 and groups["landing"][0]["request"] == "Neutral",
            "voluntary exit")
    landing = groups["landing"]
    require(len(landing) >= 10 and all(b["support"] and b["driver"] == 0 and
            math.dist((b["px"], b["py"], b["pz"]), vector(d["exitQuery"])) < .36 for b in landing[-10:])
            and math.dist(tuple(landing[-1]["p"+k] for k in "xyz"), vector(d["landing"])) < .001,
            "supported landing")
    pauses = [seq[-1] for phase, seq in phases if phase == "pause"]
    for b, x, z in zip(pauses, (4, 4, 5.3), (7, -6, -6)):
        require(b["support"] and b["move"] == 0 and math.hypot(b["px"]-x, b["pz"]-z) <= .45,
                "walk waypoint")
    for k, seq in phases:
        if k == "walk":
            require(any(b["request"] == "Forward" for b in seq) and any(b["move"] > 0 for b in seq),
                    "missing mapped walk")
    uses = d["receipts"]
    require([h["action"] for h in uses] == [3, 4, 5, 6], "unexpected action receipts")
    for h in uses:
        require(h["correctTarget"] and h["ready"] and (h["action"] == 4 or h["grounded"]),
                "receipt target or cooldown")
        if h["action"] != 4:
            require(h["hit"] and 0 < h["distance"] <= 4 and
                    abs(math.dist(vector(h["eye"]), vector(h["point"]))-h["distance"]) < .001,
                    "invalid first-hit geometry")
        require(h["absent"] == (h["action"] == 6) and h["sameLoose"] == (h["action"] != 6),
                "cargo at dispatch")
    for h in uses[2:]:
        require(h["hit"] == "OrbitalButton" and h["offPad"] and h["clear"] and not h["notice"],
                "button blocked or notice active")
    require(r["launchTextVersion"] == 2, "expected current notice")
    check_launch_text(r)
    amount = r["value"] + (r["value"]*r["bonusPercent"]//100 if r["contract"] else 0)
    require(amount == r["expected"] > 0 and r["destroyed"] and r["secondClean"] and r["second"] == EMPTY
            and r["firstLock"] == r["secondLock"] > 0 and r["realDelay"] >= 4 and
            uses[3]["network"]-r["firstLock"] >= 4 and uses[3]["real"]-uses[2]["real"] >= 4, "retry timing")
    require(groups["launch"][-1]["notice"] == r["first"] and
            any(not b["notice"] and b["network"]-r["firstLock"] >= 4 and b["absent"]
                and b["request"] == "Neutral" for b in groups["wait"]) and
            groups["retry"][-1]["notice"] == EMPTY and len(groups["confirm"]) >= 10,
            "first notice, reset or empty response")
    actions = 2
    for b in rows:
        require(actions <= b["actions"] <= actions+1 and b["actions"] <= 6 and b["bodyUses"] == 1
                and b["winchActions"] == 2 and b["speed"] <= 5, "unexpected action or speed")
        actions = b["actions"]
        if b["phase"] not in ("recab", "reenter", "depart", "stop"):
            require(b["clear"] and b["offPad"] and b["speed"] < .15, "truck or crew incursion")
        if actions < 5:
            require(b["sameLoose"] and b["net"] == r["netId"] and b["id"] == r["cargoId"] and
                    inside(b) and b["lock"] == 0, "loose identity or pad")
        elif b["phase"] != "launch":
            require(b["absent"] and b["net"] == 0 and not b["id"] and
                    abs(b["lock"]-r["firstLock"]) < .0001, "despawn or lock changed")
        delta = amount if actions >= 5 else 0
        require((b["cash"], b["quota"]) == (r["cash"]+delta, r["quota"]+delta), "balance changed")
    require(actions == 6 and all(r[s+"Cash"] == r["cash"]+amount and
            r[s+"Quota"] == r["quota"]+amount for s in ("first", "second", "final")), "credit")
    print("Verified mapped delivery", r["cargoId"], "paid once", amount, "retry delay", r["realDelay"])
    return 0


def flag(value):
    require(value in ("True", "False"), "invalid observation flag")
    return value == "True"


def audit_live(folder, r, motion, inputs, extra):
    meta = dict(line.split("=", 1) for line in (folder/"wildlife.txt").read_text(encoding="utf-8-sig").splitlines())
    seed, count = int(meta["seed"]), int(meta["actors"])
    require("live wildlife" in r["scope"] and meta["outcome"] == r["outcome"] and
            meta["cargo"] == (r.get("cargoId") or "") and int(meta["net"]) == r["netId"] and not meta["error"],
            "live outcome or cargo mismatch")
    with (folder/"exposure.csv").open(encoding="utf-8-sig", newline="") as stream:
        log = list(csv.DictReader(stream))
    require(log[0]["sample"] == "initial" and log[-1]["sample"] == "terminal" and
            finite(log[-1]["health"]) == finite(meta["health"]), "exposure bounds")
    times = [finite(e["time"]) for e in log]
    first = {}
    previous = {}
    for i, e in enumerate(log):
        require(int(e["seed"]) == seed and int(e["operator"]) == int(log[0]["operator"]) > 0 and
                int(e["truck"]) == int(log[0]["truck"]) > 0 and (not i or 0 <= times[i]-times[i-1] < .0202),
                "exposure continuity")
        require(0 <= finite(e["truckHealth"]) <= 1 and finite(e["health"]) >= 0 and
                finite(e["impact"]) >= 0 and int(e["driver"]) in (0, int(e["truck"])), "invalid vitals")
        for k in ("invulnerable", "exposed", "inShip"):
            flag(e[k])
        for k in ("health", "truckHealth", "impact", "invulnerable"):
            if e[k] != previous.get(k, e[k]):
                first.setdefault(k, (e["phase"], e["tick"], round(times[i]-times[0], 3), previous[k], e[k]))
        previous = e
    print("seed", seed, "outcome", r["outcome"], "first changes (phase, tick, elapsed s, from, to)", first)
    print("minimum HP", min(finite(e["health"]) for e in log), "minimum truck fraction",
          min(finite(e["truckHealth"]) for e in log), "peak impact", max(finite(e["impact"]) for e in log),
          "peak while driving", max((finite(e["impact"]) for e in log if int(e["driver"])), default=0),
          "invulnerable samples", sum(flag(e["invulnerable"]) for e in log))
    route = motion + extra
    crew = inputs + extra
    samples = [e for e in log if e["sample"] == "roster"]
    if not route and r["outcome"] == "operator-down":
        require(finite(meta["health"]) == 0 and int(meta["tick"]) == 0 and not crew, "setup loss")
        print("Operator down before first route sample")
        return
    require(len(samples) == len(route)+1 and len(route) == len(crew) == int(meta["tick"]) and
            samples[-1]["phase"] == meta["phase"] and count > 0, "wildlife duration")
    seen, previous_pos, travel, nearest = {}, {}, {}, {}
    modes = Counter()
    exposed = 0
    with (folder/"wildlife.csv").open(encoding="utf-8-sig", newline="") as stream:
        records = iter(csv.DictReader(stream))
        for tick, e in enumerate(samples):
            require(int(e["tick"]) == tick, "observation tick")
            on_foot = flag(e["exposed"]) and not flag(e["inShip"])
            if tick:
                a, b = route[tick-1], crew[tick-1]
                require(e["phase"] == a["phase"] and abs(finite(e["time"])-a["time"]) < .0001 and
                        int(e["operator"]) == b["operator"] and int(e["truck"]) == b["truck"] and
                        int(e["driver"]) == b["driver"], "exposure join")
                exposed += on_foot
            ids = set()
            for _ in range(count):
                w = next(records, None)
                require(w and all(w[k] == e[k] for k in ("tick", "time", "phase", "seed", "operator", "health")),
                        "wildlife row gap or mismatch")
                net = int(w["net"])
                require(net > 0 and net not in ids and net not in (r["netId"], int(e["operator"]), int(e["truck"]))
                        and w["species"] and seen.setdefault(net, w["species"]) == w["species"], "roster identity")
                ids.add(net)
                alive, active = flag(w["alive"]), flag(w["active"])
                if w["mode"] == "Missing":
                    require(not alive and not active, "missing actor marked active")
                    continue
                pos = tuple(finite(w[k]) for k in "xyz")
                if not alive:
                    continue
                require(active and w["mode"], "living wildlife paused or mode absent")
                if tick:
                    modes[w["mode"]] += 1
                    if net in previous_pos:
                        travel[net] = travel.get(net, 0) + math.dist(pos[::2], previous_pos[net][::2])
                    for label, source, prefix, key in (("operator", b, "p", "playerRange"), ("truck", a, "", "truckRange")):
                        distance = finite(w[key])
                        require(abs(distance-math.dist(pos, [source[prefix+k] for k in "xyz"])) < .002, "range mismatch")
                        event = (distance, net, w["species"], tick, e["phase"], w["mode"])
                        nearest[label] = min(nearest.get(label, event), event)
                        if label == "operator" and on_foot:
                            nearest["exposed"] = min(nearest.get("exposed", event), event)
                    previous_pos[net] = pos
            require(len(seen) == count, "changed roster")
        require(next(records, None) is None, "extra wildlife rows")
    print("staged cargo net", r["netId"], "other actors", seen, "live route modes", dict(modes))
    print("roster", count, "living actors with XZ movement", sum(v > 0 for v in travel.values()),
          "summed XZ metres", round(sum(travel.values()), 2), "exposed route ticks", exposed,
          "closest (m, net, species, tick, phase, mode)", nearest)
    if r["outcome"] == "player-delivered":
        require(sum(travel.values()) > 0 and any(k != "Inactive" for k in modes), "no measured live movement")


def verify(folder):
    r, d = [json.loads((folder / (k+".json")).read_text(encoding="utf-8-sig")) for k in ("result", "delivery")]
    require(r["complete"] and not r["error"] and r["run"] == folder.name and r["outcome"] and
            (folder / "result.txt").read_text(encoding="utf-8-sig").strip() == "PASS capture only " + r["outcome"],
            "incomplete capture or mismatched folder")
    path = folder / "delivery.csv"
    motion, inputs = read_csv(folder / "motion.csv"), read_csv(folder / "input.csv")
    rows = continuation(path) if path.exists() else []
    if "live wildlife" in r["scope"] or folder.parent.name == "PlayerLiveDeliveryChecks" or (folder/"wildlife.txt").exists():
        audit_live(folder, r, motion, inputs, rows)
        if not motion and not rows and r["outcome"] == "operator-down":
            return 1
    return audit_delivery(r, d, motion, inputs, rows)


if __name__ == "__main__":
    try:
        require(len(sys.argv) == 2, __doc__)
        sys.exit(verify(Path(sys.argv[1])))
    except (ValueError, OSError, KeyError, TypeError, IndexError, csv.Error) as exc:
        print("Invalid capture", exc, file=sys.stderr)
        sys.exit(2)
