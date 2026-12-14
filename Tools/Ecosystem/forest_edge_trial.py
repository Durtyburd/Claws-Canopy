"""Compare two ForestEdgeTrials timestamp folders. Usage: forest_edge_trial.py OPEN BAND.

Capture integrity, live contact outcomes and projected hazards are separate.
No actual exit or unload is requested. Thin walls are point projections only.
"""
import argparse
import csv
import math
from pathlib import Path

from forest_edge import verify, require, near


def read(folder, name):
    with (folder/(name+".csv")).open(encoding="utf-8-sig", newline="") as f:
        rows = list(csv.DictReader(f))
    require(all(None not in r and None not in r.values() for r in rows), name+" incomplete row")
    return rows


def motion(rows, actor, band):
    data = [r for r in rows if r["actor"] == actor]
    phases = ["settle","approach","brake","retreat"]
    require(list(dict.fromkeys(r["phase"] for r in data)) == phases, actor+" phases")
    contacts = []
    for i,r in enumerate(data):
        phase = r["phase"]
        require(int(r["tick"]) == i and (not i or
                (phases.index(phase) >= phases.index(data[i-1]["phase"]) and
                 near(float(r["time"])-float(data[i-1]["time"]),.02))), actor+" tick gap")
        axis = dict(settle=0,approach=1,brake=0,retreat=-1)[phase]
        require(near(float(r["input"]),axis*(.16 if actor=="truck" else 1)) and
                r["brake"]==str(axis==0) and r["attached"]==str(actor=="truck"), actor+" driver state")
        require(all(math.isfinite(float(r[k])) for k in ("x","y","z","vz","gap","time","normalZ")),
                actor+" nonfinite")
        if int(r["contacts"])>0:
            require(r["firstWall"]=="Edge trial south",actor+" unexpected contact")
            contacts.append(r)
    start = [r for r in data if r["phase"]=="settle"]
    require(len(start)==40 and start[-1]["grounded"]=="True",actor+" settle")
    minimum = min(float(r["gap"]) for r in data)
    retreat = float(data[-1]["z"])-min(float(r["z"]) for r in data)
    first = next((int(r["tick"]) for r in contacts if r["phase"]=="approach"),None)
    held = sum(r["phase"]=="approach" and first is not None and int(r["tick"])>=first for r in data)
    supported = all(r["support"]!="none" and float(r["z"])>-32 for r in data)
    outcome = ((held>=20 and minimum>=-.12 and any(float(r["normalZ"])>.5 for r in contacts))
               if band else (minimum<=0 and not contacts))
    print(f"{actor} min face gap {minimum:.4f}m, wall ticks {len(contacts)}, held {held}, "
          f"retreat {retreat:.3f}m, root support {supported}")
    return [float(start[-1][k]) for k in ("x","y","z","gap")], (
        outcome and supported and float(data[-1]["z"])>=-26 and retreat>1 and not int(data[-1]["contacts"]))


def projections(rows):
    ids = {(corner,yaw,gap,k) for corner in (-1,0,1) for yaw in (-90,0,90)
           for gap in (.1,.5,1,2,2.5) for k in ("exit","unload","winch")}
    result = {}
    for r in rows:
        key = int(r["corner"]),int(r["yaw"]),float(r["gap"]),r["kind"]
        m = min(150-abs(float(r["x"])),float(r["z"])+32)
        require(key in ids and key not in result and near(m,float(r["margin"])) and
                0<=int(r["ringSupported"])<=8, f"Projection {key}")
        result[key] = r
    require(result.keys()==ids,"Missing projections")
    for corner in (False,True):
        subset = [r for k,r in result.items() if bool(k[0])==corner]
        exits = [r for r in subset if r["kind"]=="exit"]
        loads = [r for r in subset if r["kind"]=="unload"]
        def lacks_ground(r):
            return (r["support"]=="none" or not -.08<=float(r["y"])-float(r["supportY"])<=1
                    or int(r["ringSupported"])<8)
        print("corner" if corner else "south",
              "legacy-clear with missing/uneven support",sum(not r["legacyOverlap"] and lacks_ground(r) for r in exits),
              "standing overlap",sum(bool(r["standingOverlap"]) for r in exits),
              "exit beyond .25m",sum(float(r["margin"])<-.25 for r in exits),
              "forced exit in band",sum("Edge trial " in r["standingOverlap"] for r in exits),
              "unload beyond .25m",sum(float(r["margin"])<-.25 for r in loads),
              "unload sphere touching band",sum("Edge trial " in r["proxyOverlap"] for r in loads))
    return result


def arm(folder, band):
    label = "band" if band else "open"
    require((folder/"result.txt").read_text().startswith("PASS "+label+" "), "Incomplete "+label)
    print(label)
    controls = True
    for phase in ("before","active","restored"):
        rows = read(folder,phase)
        checked = verify(rows)
        has_wall = band and phase=="active"
        require(any("Edge trial " in r["path"] for r in rows)==has_wall,phase+" wall state")
        for lane,y in (("river",-2.75),("bridgeWest",.1432),("bridgeEast",.1452)):
            require(near(checked[lane,"down",28][1],y),lane+" support")
        # Restored truck and crew can occupy the sweep. Check wall removal above.
        if phase!="restored":
            for shape,d in (("box",4.4),("capsule",6.7)):
                distance,_,hit = checked["south",shape,0]
                print(phase,shape,distance,hit)
                controls &= (abs(distance-(d if has_wall else 14))<.03 and
                             ("Edge trial south" in hit)==has_wall)
    side_rows = read(folder,"sides")
    expected = {(s,z,y) for s in (-1,1) for z in (69,70,71) for y in (-20.1,-19.9,-2.85,-2.65,-.62)}
    require(len(side_rows)==30 and {(int(r["side"]),float(r["z"]),float(r["y"])) for r in side_rows}
            == expected,"Side probes")
    controls &= all(near(float(r["wallDistance"]),3 if band and float(r["y"])>-20 else -1) for r in side_rows)
    print("side volume capsule intersections",[(r["side"],r["name"]) for r in read(folder,"overlaps")
                                              if r["type"]=="CapsuleCollider"])
    rows = read(folder,"motion")
    require({r["actor"] for r in rows}=={"foot","truck"},"Actors")
    starts = {}
    for actor in ("foot","truck"):
        starts[actor],ok = motion(rows,actor,band)
        controls &= ok
    return starts,projections(read(folder,"projected")),controls


def compare(a,b):
    first,p,ok = arm(a,False)
    second,q,other = arm(b,True)
    require(all(abs(x-y)<.03 for actor in first for x,y in zip(first[actor],second[actor])),
            "Unmatched settled starts")
    require(all(abs(float(p[k][axis])-float(q[k][axis]))<.03 for k in p for axis in ("x","y","z")),
            "Unmatched projected points")
    require(ok and other,"Review live motion or control differences above")
    print("Matched live approaches and retreats. Projections do not certify exit or unload safety.")


if __name__=="__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("open",type=Path)
    parser.add_argument("band",type=Path)
    args = parser.parse_args()
    compare(args.open,args.band)
