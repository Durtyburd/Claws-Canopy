"""Check RP01 records against trace and analytic primitive distances. No writes."""
import csv
import json
import math
import sys
from pathlib import Path


def check(condition, field):
    if not condition:
        raise ValueError(field)


def vec(s):
    x,y,z = map(float,s.strip("()").split(","))
    check(all(map(math.isfinite,(x,y,z))),s)
    return x,y,z


def near(x,y):
    check(abs(x-float(y))<.00002,(x,y))


def gap(p,h):
    a,b = vec(h["A"]),vec(h["B"])
    d = tuple(y-x for x,y in zip(a,b))
    length2 = sum(x*x for x in d)
    t = sum((x-y)*z for x,y,z in zip(p,a,d))/length2 if length2 else 0
    q = tuple(x+max(0,min(1,t))*y for x,y in zip(a,d))
    return math.dist(p,q)-float(h["radius"])


def surface(p,h):
    x,y,z = vec(h["point"])
    near(p[0],x)
    near(p[2],z)
    near(p[1]-y,h["clearance"])
    check(vec(h["normal"])[1]>.5,h["support"])


def verify(folder,stage,report,rows):
    lines = (folder/(stage+".pair.txt")).read_text(encoding="utf-8-sig").splitlines()
    check(lines[0].startswith("RP01 ") and lines[1]=="VALID",stage)
    def fields(s):
        return dict(w.split("=",1) for w in s.split() if "=" in w)
    head = fields(lines[0])
    photo, = [p for p in report["photos"] if p["label"]==stage]
    row = rows[photo["tick"]]
    check(head["label"]==stage and head["tick"]==row["tick"] and
          int(head["net"])==int(row["net"])==report["netId"] and row["id"]==report["cargoId"],head)
    bones = [fields(l) for l in lines if l.startswith("bone=")]
    hulls = [fields(l) for l in lines if l.startswith("hull=")]
    check(len(bones)==len(hulls)==15 and {int(h["bone"]) for h in hulls}==set(range(15)),"roster")
    for i,b in enumerate(bones):
        check(int(b["bone"])==i,i)
        for k,key in (("rb","bodyGap"),("copy","copyGap")):
            near(math.dist(vec(b[k]),vec(b["source"])),b[key])
    near(math.dist(vec(bones[0]["source"]),[float(row["root"+a]) for a in "XYZ"]),0)
    for i,h in enumerate(hulls):
        check(int(h["hull"])==i,i)
        x,y,z = min((vec(h["A"]),vec(h["B"])),key=lambda p:p[1])
        low = vec(h["bottom"])
        near(math.dist(low,(x,y-float(h["radius"]),z)),0)
        near(low[1],h["boundsMinY"])
        surface(low,h)
    near(min(float(h["boundsMinY"]) for h in hulls),row["minY"])
    meta, = [fields(l) for l in lines if l.startswith("vertices=")]
    check(0<=float(meta["maxBakeError"])<=.0001 and int(meta["vertices"])==photo["vertices"],meta)
    print(stage,head["tick"],meta)
    for key in ("copyGap","bodyGap","clearance"):
        item = (min if key=="clearance" else max)(hulls if key=="clearance" else bones,key=lambda b:float(b[key]))
        print(key,item["name"],item[key])
    values = {}
    for n,l in enumerate(lines):
        if not l.startswith("vertex="):
            continue
        f = fields(l)
        i = f["vertex"]
        weights = [w.split(":") for w in f["weights"].split(",")]
        near(sum(float(w) for _,w in weights),1)
        points = {}
        print(i,[(bones[int(j)]["name"],round(float(w),4)) for j,w in weights])
        for j,k in enumerate(("source","baked")):
            h = fields(lines[n+1+j])
            p = points[k] = vec(h[k])
            surface(p,h)
            distances = [gap(p,b) for b in hulls]
            nearest = min(distances)
            near(nearest,h["signed"])
            near(distances[int(h["signedHull"])],nearest)
            near(max(0,nearest),h["outside"])
            near(max(0,distances[int(h["liveHull"])]),h["outside"])
            print(k,h["support"],h["clearance"],hulls[int(h["liveHull"])]["name"],round(nearest,6))
            if k=="baked" and i==meta["strideWorst"]:
                near(-float(h["clearance"]),photo["maxDepth"])
                check(int(i)%max(1,photo["vertices"]//1024)==0,"stride")
        near(math.dist(vec(f["bakedMinusSource"]),[x-y for x,y in zip(points["baked"],points["source"])]),0)
        values[i] = points
    check(set(values)=={meta[k] for k in ("sourceMin","bakedMin","strideWorst")},"witness roster")
    for k in ("source","baked"):
        near(values[meta[k+"Min"]][k][1],min(v[k][1] for v in values.values()))


if __name__=="__main__":
    folder = Path(sys.argv[1])
    report = json.loads((folder/"result.json").read_bytes())
    with (folder/"motion.csv").open(newline="",encoding="utf-8-sig") as file:
        rows = {int(r["tick"]):r for r in csv.DictReader(file,quoting=csv.QUOTE_NONE)}
    for stage in ("pickup","pad"):
        verify(folder,stage,report,rows)
    print("Both RP01 summaries verified")
