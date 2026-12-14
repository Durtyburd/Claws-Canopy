"""Read-only verifier for the six solo unload captures."""
import csv
import math
import sys
from collections import defaultdict
from pathlib import Path


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def vector(row, prefix=""):
    values = tuple(float(row[prefix+k]) for k in "xyz")
    require(all(map(math.isfinite, values)), "nonfinite "+prefix)
    return values


def rows(folder, name):
    with (folder/(name+".csv")).open(encoding="utf-8-sig", newline="") as stream:
        for r in csv.DictReader(stream):
            require(None not in r and None not in r.values(), name+" width")
            yield (r["trial"], r["phase"], int(r["tick"])), r


def review(folder):
    states = {}
    arms = defaultdict(dict)
    rays = defaultdict(dict)
    hits = defaultdict(list)
    trials = [s+"_"+m for s in ("Raptor","Compy") for m in ("flat","wall","ledge")]
    for k,r in rows(folder,"states"):
        require(k not in states and k[0] in trials, "unexpected state")
        states[k] = r
        vector(r)
        vector(r,"com_")
    for k,r in rows(folder,"limbs"):
        require(k in states and r["body"] not in arms[k], "limb identity")
        arms[k][r["body"]] = r
        for prefix in ("","v","w","a","b"):
            vector(r,prefix)
        require(float(r["radius"])>0, "limb radius")
    for k,r in rows(folder,"support"):
        label = (r["body"],r["sample"])
        require(k in states and label not in rays[k], "support identity")
        rays[k][label] = r
        if r["object"]!="none":
            require(math.isfinite(float(r["gap"])), "gap")
            vector(r,"n")
    for k,r in rows(folder,"overlaps"):
        require(k in states and r["body"] in arms[k] and math.isfinite(float(r["depth"])), "overlap")
        hits[k].append(r)
    ids = set()
    for trial in trials:
        def key(phase,t=0):
            return trial,phase,t
        keys = [k for k in states if k[0]==trial]
        require(keys and keys[0][1]=="sleep" and 1<=keys[0][2]<=900, trial+" sleep")
        expected = [keys[0],key("pickup"),key("hook"),key("secure")]
        expected.extend(key("bed",i) for i in range(1,26))
        expected.extend(key(p) for p in ("before","projected","immediate"))
        follow = [key("follow",i) for i in range(1,151)]
        require(keys==expected+follow, trial+" cadence")
        names = set(arms[keys[0]])
        require(len(names)==15 and all(r["sleep"]=="True" for r in arms[keys[0]].values()),"sleeping bodies")
        samples = {(n,s) for n in names for s in ("a","center","b")}
        identity = states[keys[0]]["id"]
        require(identity!="0" and identity not in ids,"fresh spawn")
        ids.add(identity)
        for k in keys:
            require(states[k]["id"]==identity and set(arms[k])==names and set(rays[k])==samples, str(k))
        before,projected,now = [key(p) for p in ("before","projected","immediate")]
        pre,post = states[before],states[now]
        require(states[key("hook")]["accepted"]==states[key("secure")]["accepted"]=="True","hook/secure")
        require(pre["bed"]=="1" and pre["hook"]=="False" and int(pre["revision"])>0 and
                all(pre[x]=="True" for x in ("claimed","attached","secured","kinematic")),"bed claim")
        require(all(r["kinematic"]=="True" for r in arms[before].values()),"bed freeze")
        require(math.dist(vector(pre,"com_"),(-.65,vector(states[projected])[1]+.6,-1.25))<.011,"bed slot")
        require(post["accepted"] in ("True","False"), "missing result")
        accepted = post["accepted"]=="True"
        target = projected if accepted else before
        drift = max(math.dist(vector(arms[target][n]),vector(arms[now][n])) for n in names)
        desired = "False" if accepted else "True"
        stable = all(states[k]["bed"]==("0" if accepted else "1") and states[k]["hook"]=="False" and
                     all(states[k][x]==desired for x in ("claimed","attached","secured","kinematic")) and
                     all(r["kinematic"]==desired for r in arms[k].values()) and
                     states[k]["revision"]==post["revision"] for k in [now]+follow)
        stable &= (int(post["revision"])>int(pre["revision"]) if accepted else pre["revision"]==post["revision"])
        def count(k, obj):
            return sum(r["object"]=="Unload fixture/"+obj for r in rays[k].values())
        def depths(k):
            return [r for r in hits[k] if r["penetrating"]=="True" and float(r["depth"])>0]
        def worst(keys):
            return max(((float(r["depth"]),k[2],r["body"],r["object"]) for k in keys for r in depths(k)),default=None)
        wall = any(r["object"]=="Unload fixture/Wall" for r in depths(projected))
        control = (wall if trial.endswith("wall") else count(projected,"Catch")==45 if trial.endswith("ledge")
                   else count(projected,"Deck")==45 and not depths(projected))
        speed = max((math.hypot(*vector(r,"v")),k[2],n) for k in follow for n,r in arms[k].items())
        print(trial, "control",control, "accepted",accepted, "claim/revision consistent",stable,
              pre["revision"],"->",post["revision"],"status",post["status"])
        print("  projected deck/wall/catch rays",*[count(projected,obj) for obj in ("Deck","Wall","Catch")],
              "worst penetration m, tick, limb, object",worst([projected]))
        print("  immediate deviation m",round(drift,6),"penetration",worst([now]),"follow",worst(follow))
        print("  peak m/s, tick, limb",speed,"COM change y m",round(vector(states[follow[-1]],"com_")[1]-vector(post,"com_")[1],4),
              "final catch rays",count(follow[-1],"Catch"))
    print("Verified",len(states),"snapshots across six trials. Review outcomes separately.")


if __name__=="__main__":
    review(Path(sys.argv[1]))
