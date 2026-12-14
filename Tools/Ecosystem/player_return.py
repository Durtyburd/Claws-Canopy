"""python -B Tools/Ecosystem/player_return.py <PlayerReturnChecks/run>
Exit 0 for a supported mapped exit, 1 for an adverse outcome, 2 for invalid evidence.
"""
import csv
from itertools import groupby
import json
import math
from pathlib import Path
import sys

from return_haul import finite, require

PHASES = "pickup aim hook face walk arrive reel secure cab enter drive brake exit land".split()


def read_csv(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream, quoting=csv.QUOTE_NONE))
    for row in rows:
        for key, value in row.items():
            require(key and value is not None, "malformed row")
            if key in ("foot", "grounded", "brake", "reel", "exitClear", "support", "attached",
                       "owned", "secured", "frozen"):
                require(value in ("True", "False"), key)
                row[key] = value == "True"
            elif key not in ("phase", "request", "key", "turnKey", "id", "status", "truckOther", "loadOther"):
                row[key] = int(value) if key == "revision" else finite(value)
    return rows


def audit(r, motion, inputs, *, dock=False, delivery=False):
    require(len(inputs) == len(motion) == r["ticks"] > 0 and r["cargoId"] and r["netId"] > 0, "counts or ID")
    player, truck = inputs[0]["operator"], inputs[0]["truck"]
    require(player > 0 and truck > 0 and len({player, truck, r["netId"]}) == 3, "invalid identities")
    for i, (a, b) in enumerate(zip(motion, inputs), 1):
        require(a["tick"] == b["tick"] == i and a["phase"] == b["phase"], "tick or phase mismatch")
        require(a["id"] == r["cargoId"] and a["net"] == r["netId"] and
                b["operator"] == player and b["truck"] == truck, "identity changed")
        if i > 1:
            require(abs(a["time"] - motion[i-2]["time"] - .02) <= .00011, "time gap")
            for counter in ("bodyUses", "winchActions", "actions", "inputs", "revision"):
                require(b[counter] >= inputs[i-2][counter], "counter reset")
    phases = [(p, list(seq)) for p, seq in groupby(inputs, lambda b: b["phase"])]
    expected = PHASES + ["unload", "loose"] if dock else PHASES
    require([p for p, _ in phases] == expected[:len(phases)], "unexpected phase sequence")
    print(r["outcome"], r["detail"], r["scope"])
    for name, seq in phases:
        b = seq[-1]
        a = motion[int(b["tick"])-1]
        print(name, len(seq), "truck X", a["x"], "speed", a["speed"], "range", b["range"],
              "driver", b["driver"], "status", a["status"])
    outcomes = ("docked-unloaded", "placement-miss") if dock else ("supported-exit",)
    if r["outcome"] not in (("player-delivered",) if delivery else outcomes):
        return 1
    groups = dict(phases)
    require(len(groups) == len(expected) and all(r[k] for k in
            ("setup", "hookClear", "cableClear", "hooked", "secured")), "missing milestone")
    require(r["parts"] == r["joints"]+1 > 1 and r["unloaded"] is dock and r["credited"] is delivery, "unexpected scope")
    for a in motion:
        require(a["cash"] == r["cash"] and a["quota"] == r["quota"] and a["speed"] <= 5 and
                (dock or (abs(a["z"]-40) <= 1 and a["x"] >= 12)), "route or balance changed")
        if a["phase"] in ("face", "walk", "arrive", "reel"):
            require(a["attached"] and a["owned"] and not a["secured"] and
                    inputs[int(a["tick"])-1]["target"] == r["netId"], "hook lost")
        if a["phase"] in ("cab", "enter", "drive", "brake", "exit", "land"):
            require(a["attached"] and a["owned"] and a["secured"] and a["count"] == 1 and
                    a["frozen"] and a["partsFrozen"] == r["parts"], "bed state")
    require(math.hypot(motion[0]["x"]-20, motion[0]["z"]-40) <= .25 and
            not motion[0]["attached"] and inputs[0]["foot"] and inputs[0]["grounded"] and
            inputs[0]["range"] > 5 and inputs[0]["reach"] <= 4 and 3.5 < motion[0]["cable"] <= 30,
            "pickup geometry")
    bindings = {}
    for row in inputs:
        action, key = row["request"], row["key"]
        if row["phase"] == "exit" and action == "Use":
            require(key == bindings["Use"] + "+" + bindings["Brake"], "exit chord")
            key = bindings["Use"]
        require((action == "Neutral") == (key == "None"), "key state")
        require(bindings.setdefault(action, key) == key, "binding changed")
    require(len(set(bindings.values())) == len(bindings), "overlapping bindings")
    for phase, action in (("hook", "Use"), ("walk", "Forward"), ("reel", "Reel"), ("secure", "Secure"),
                          ("enter", "Use"), ("drive", "Forward"), ("brake", "Brake"), ("exit", "Use")):
        require(any(b["request"] == action for b in groups[phase]), "missing input " + phase)
    hook = groups["hook"]
    require(groups["aim"][-1]["ray"] == r["netId"] and any(b["pending"] == r["netId"] for b in hook)
            and hook[-1]["bodyUses"] == 1 and hook[-1]["target"] == r["netId"] and hook[-1]["reach"] <= 4
            and hook[-1]["range"] > 5, "mapped hook")
    require(any(b["move"] > 0 and b["foot"] for b in groups["walk"]) and
            groups["arrive"][-1]["range"] < 5 and groups["arrive"][-1]["grounded"], "walk to winch")
    reel = groups["reel"]
    require(len(reel) == r["reelTicks"] and any(b["reel"] and b["range"] < 5 and
            motion[int(b["tick"])-1]["status"] == "Reeling" for b in reel)
            and motion[int(reel[0]["tick"])-2]["cable"] > 3.5 >= motion[int(reel[-1]["tick"])-1]["cable"],
            "reel crossing")
    secure = groups["secure"][-1]
    require(secure["winchActions"] == 1 and secure["range"] < 5 and
            secure["revision"] > reel[-1]["revision"] and groups["cab"][-1]["ray"] == truck and
            groups["enter"][-1]["actions"] == 1, "secure and cab interaction")
    require(all(b["driver"] == truck for b in groups["drive"] + groups["brake"]) and
            any(b["move"] > 0 for b in groups["drive"]) and
            min(a["x"] for a in motion if a["phase"] == "drive") <= 15, "driver or displacement")
    brake = groups["brake"]
    require(len(brake) >= 15 and all(b["brake"] and b["move"] == 0 and motion[int(b["tick"])-1]["speed"] < .15
            for b in brake[-15:]), "brake stop")
    require(groups["exit"][0]["request"] == "Use" and all(b["request"] == "Brake" for b in groups["exit"][1:])
            and groups["land"][0]["request"] == "Neutral", "brake hold and release")
    end = groups["land"][-1]
    require(end["actions"] == 2 and end["bodyUses"] == end["winchActions"] == 1 and
            end["inputs"] > inputs[0]["inputs"] and len(groups["land"]) >= 10, "command receipts")
    for b in groups["land"][-10:]:
        require(b["driver"] == 0 and b["foot"] and b["grounded"] and b["exitClear"] and b["support"]
                and math.hypot(b["px"]-b["exitX"], b["pz"]-b["exitZ"]) < .25 and
                abs(b["py"]-b["exitY"]) < .25, "unsupported exit")
    print("Verified mapped pickup through supported exit", r["cargoId"], bindings)
    return 0


def verify(folder):
    r = json.loads((folder / "result.json").read_text(encoding="utf-8-sig"))
    require(r["complete"] and not r["error"] and r["run"] == folder.name and r["outcome"] and
            (folder / "result.txt").read_text(encoding="utf-8-sig").strip() == "PASS capture only " + r["outcome"],
            "incomplete capture or mismatched directory")
    return audit(r, read_csv(folder / "motion.csv"), read_csv(folder / "input.csv"))


if __name__ == "__main__":
    try:
        require(len(sys.argv) == 2, __doc__)
        sys.exit(verify(Path(sys.argv[1])))
    except (ValueError, OSError, KeyError, TypeError, csv.Error) as exc:
        print("Invalid capture", exc, file=sys.stderr)
        sys.exit(2)
