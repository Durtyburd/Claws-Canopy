"""Check a pre-night -csdev -cs-bank-egress-check result.json or its run folder.

Exit refusal, motion, pose mismatches and camera effects are observations.
Failures of the recording contract raise ValueError or missing field errors.
"""
import argparse
import json
import math
from itertools import groupby
from pathlib import Path


def require(ok, label):
    if not ok:
        raise ValueError(label)


def xyz(v):
    return tuple(v[k] for k in "xyz")


def xz(v):
    return v["x"], v["z"]


def wet(v):
    x, y, z = xyz(v)
    if abs(x) > 150 or abs(z-70) > 8:
        return 0.
    t = min(1., max(0., (-.54-y)/.25))
    return t*t*(3-2*t)


def finite(obj):
    if isinstance(obj, dict):
        for v in obj.values():
            finite(v)
    elif isinstance(obj, list):
        for v in obj:
            finite(v)
    elif isinstance(obj, float):
        require(math.isfinite(obj), "nonfinite reading")


def camera(view, phase, tick):
    low = phase == "crouch"
    require(view["requestedLow"] == low and view["tick"] == tick["tick"] and
            abs(view["time"]-tick["time"]) < .0001 and
            math.dist(xyz(view["feet"]),xyz(tick["feet"])) < .001, phase+" end-of-frame alignment")
    actual = view["camera"]
    x,y,z = xyz(view["feet"])
    expected = (x,y+(.65 if view["crouched"] else 1.65),z)
    requested = (x,y+(.65 if low else 1.65),z)
    require(math.dist(requested,xyz(view["requested"]))<.001, phase+" requested view")
    pose_ok = (view["crouched"] == low == tick["crouched"] and
               abs(view["height"]-(.8 if low else 1.8)) < .001 and
               abs(view["eyeHeight"]-(.65 if low else 1.65)) < .001)
    view_ok = (math.dist(xyz(actual),expected)<.001 and
               math.dist(xyz(actual),xyz(view["expected"]))<.001)
    wet_ok = (abs(view["immersion"]-wet(actual))<.0001 and
              abs(view["calculated"]-wet(actual))<.0001 and
              abs(view["requestedImmersion"]-wet(view["requested"]))<.0001)
    print(f"  {phase} low={view['crouched']} feetY={y:.4f} cameraY={actual['y']:.4f} "
          f"requestedY={requested[1]:.4f} immersion={view['immersion']:.4f} "
          f"expected={wet(actual):.4f} poseOK={pose_ok} cameraOK={view_ok} immersionOK={wet_ok}")
    return pose_ok,view_ok,wet_ok


def check(t):
    name = t["name"]
    bed = name == "bed"
    survey = (-23.58128,-2.75,69) if bed else (-23.6,-1.24071,65.4)
    require(math.dist(xyz(t["survey"]),survey)<.001, name+" survey")
    groups = [(key,list(g)) for key,g in groupby(t["ticks"],lambda r:r["phase"])]
    rows = dict(groups)
    poses = {}
    sequence = ["settle","exit"]
    if t["detached"]:
        poses = {"standing":50,"crouch":25,"standAgain":25}
        sequence.extend(poses)
        if not bed:
            sequence.extend(["walk","hold"])
            poses["hold"] = 25
    require([k for k,_ in groups]==sequence,name+" phases")
    previous = None
    for phase,data in groups:
        count = {"settle":51,"exit":1,**poses}.get(phase,len(data))
        start = 0 if phase in ("settle","exit") else 1
        require([r["tick"] for r in data]==list(range(start,start+count)),name+" ticks "+phase)
        for r in data:
            if previous is not None:
                require(abs(r["time"]-previous-(0 if phase=="exit" else .02))<.0001,name+" fixed cadence")
            previous = r["time"]
            require(r["attached"]==(phase=="settle" or not t["detached"]) and
                    r["driven"]==r["attached"] and r["enabled"]!=r["attached"], name+" seat telemetry")
    settle = rows["settle"][-1]
    released = rows["exit"][0]
    require(math.dist(xyz(released["feet"]),xyz(t["actual"]))<.001,name+" exit reading")
    drift = math.dist(xz(settle["truck"]),xz(t["survey"]))
    print(f"{name} allowed={t['allowed']} detached={t['detached']} outcome={t['outcome']} "
          f"settledXZdrift={drift:.4f}m first={t.get('first') or 'miss'} "
          f"floorY={t['floor']['y']:.4f} actual={tuple(round(n,4) for n in xyz(t['actual']))}")
    print("  truck penetration ticks",sum(bool(r["truckIncursions"]) for r in t["ticks"]),
          "on-foot standing overlap ticks",sum(not r["attached"] and bool(r["standingOverlaps"]) for r in t["ticks"]))
    if t["allowed"]!=t["detached"]:
        print("  exit prediction disagreed with observed driver state")
    require([v["phase"] for v in t["views"]]==list(poses),name+" camera phases")
    frames = [v["frame"] for v in t["views"]]
    require(frames==sorted(set(frames)),name+" camera frame order")
    for v in t["views"]:
        camera(v,v["phase"],rows[v["phase"]][-1])
    if not t["detached"] or bed:
        require(t["outcome"]==("comparison" if t["detached"] else "refused") and not t["route"],
                name+" control outcome")
        return
    direct = name=="direct"
    goals = ([(t["actual"]["x"],62),(-26,61.5),(-26,58)] if direct else [(-32,62),(-32,58)])
    require(len(t["route"])==len(goals) and all(math.dist(xz(p),g)<.001 for p,g in zip(t["route"],goals)),
            name+" route")
    walk = rows["walk"]
    require(1<=len(walk)<=300,name+" walk length")
    next_goal = 0
    for r in walk:
        require(next_goal<len(goals) and r["waypoint"]==next_goal,name+" target order")
        if math.dist(xz(r["feet"]),goals[next_goal])<=.12:
            next_goal += 1
    reached = next_goal==len(goals)
    require(t["outcome"]==("reached" if reached else "incomplete") and
            (reached or len(walk)==300),name+" inconsistent termination")
    positions = [xz(rows["standAgain"][-1]["feet"])] + [xz(r["feet"]) for r in walk]
    distances = [math.dist(a,b) for a,b in zip(positions,positions[1:])]
    streak = max((len(list(group)) for still,group in groupby(distances,lambda d:d<.0001)
                  if still), default=0)
    print(f"  travel {sum(distances):.3f}m, largest XZ step {max(distances):.4f}m, "
          f"longest stationary run {streak} ticks (<0.1 mm per tick)")
    last = rows["hold"][-1]
    dry = (last["grounded"] and last["feet"]["y"]>-.62 and last["supportY"]>-.62 and
           "South shaped forest terrain" in last["support"] and abs(last["feet"]["y"]-last["supportY"])<.35)
    print(f"  {next_goal}/{len(goals)} waypoints in {len(walk)} ticks, final goal error "
          f"{math.dist(xz(last['feet']),goals[-1]):.3f}m dry ground={dry} support={last['support']} "
          f"side-contact ticks={sum(bool(r['flags']&1) for r in walk)} "
          f"ungrounded ticks={sum(not r['grounded'] for r in walk)}")


def verify(data):
    finite(data)
    require(data["complete"] and not data["error"] and data["scene"]=="LoggingForestBlockout" and
            data["preNight"] and data["solo"] and data["slotless"] and not data["listening"] and
            abs(data["step"]-.02)<.000001, "Incomplete or non-isolated pre-night capture")
    require([t["name"] for t in data["trials"]]==["direct","southwest","bed"],"Trial matrix")
    for t in data["trials"]:
        check(t)
    print("PASS pre-night capture integrity. Review the individual outcomes above.")


if __name__=="__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture",type=Path)
    path = parser.parse_args().capture
    if path.is_dir():
        path = path/"result.json"
    verify(json.loads(path.read_text(encoding="utf-8-sig")))
