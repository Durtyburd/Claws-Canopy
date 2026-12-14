"""Replay five frozen RB01 witnesses. Python standard library, no writes."""
import json
import math
from pathlib import Path
import sys

from verify_pair import check, gap, vec


def row(line):
    return dict(token.split("=",1) for token in line.split() if "=" in token)


def close(a,b,eps=.0001):
    check(math.dist(a,b)<=eps,(a,b))


def read(folder,label,report):
    lines=(folder/(label+".bind.txt")).read_text(encoding="utf-8-sig").splitlines()
    check(lines[0].startswith("RB01 ") and lines[1]=="VALID",lines[:2])
    head=row(lines[0])
    tick=0 if label=="death" else next(p["tick"] for p in report["photos"] if p["label"]==label)
    check(head["label"]==label and int(head["net"])==report["netId"] and int(head["tick"])==tick,head)
    meta=row(lines[2])
    check(meta["vertices"]=="4322" and abs(float(meta["length"])-12)<.001,meta)
    slots={int(row(l)["slot"]):row(l) for l in lines if l.startswith("slot=")}
    check(set(slots)==set(range(15)),label)
    close(vec(slots[0]["site"]),vec(meta["com"]))
    for k in range(1,15):
        close(vec(slots[k]["site"]),vec(slots[k]["copy"]))
    if label=="death":
        hulls={int(row(l)["shape"]):row(l) for l in lines if l.startswith("shape=")}
    else:
        pair=(folder/(label+".pair.txt")).read_text(encoding="utf-8-sig").splitlines()
        check(pair[1]=="VALID" and row(pair[0])["tick"]==head["tick"],label)
        hulls={int(row(l)["bone"]):row(l) for l in pair if l.startswith("hull=")}
    check(set(hulls)==set(slots),label)
    points={}
    for j,line in enumerate(lines):
        if not line.startswith("vertex="):
            continue
        v=row(line)
        via={int(row(l)["via"]):row(l) for l in lines[j+1:j+16]}
        check(set(via)==set(slots),label)
        w={int(k):float(a) for k,a in (x.split(":") for x in v["weights"].split(","))}
        check(len(w)==4 and min(w.values())>=0 and abs(sum(w.values())-1)<1e-5,w)
        for key in ("source","copy"):
            close(blend(via,key,w),vec(v[key]))
        close(vec(v["reference"]),vec(v["copy"]))
        points[int(v["vertex"])]=(v,via,w)
    check(set(points) in ({2819,2984,934,935,1028},{2819,2984,934,935,1028,1927}),label)
    return head,meta,slots,hulls,points


def blend(via,key,w):
    return tuple(sum(vec(via[k][key])[axis]*a for k,a in w.items()) for axis in range(3))


def nearest(point,hulls):
    d,k=min((gap(point,h),k) for k,h in hulls.items())
    return hulls[k]["name"],round(d,5)


def run(folder):
    report=json.loads((folder/"result.json").read_bytes())
    start,meta,slots,hulls,points=read(folder,"death",report)
    names=[slots[i]["name"] for i in range(15)]
    print("slot order",names)
    for s in slots.values():
        close(vec(s["inversePivot"]),vec(s["copy"]))
        close(vec(s["source"]),vec(s["copy"]))
    print("inverse pivot vs copy max m",max(math.dist(vec(s["inversePivot"]),vec(s["copy"])) for s in slots.values()))
    print("root COM vs root shape midpoint m",math.dist(vec(meta["com"]),
          [(x+y)/2 for x,y in zip(vec(hulls[0]["A"]),vec(hulls[0]["B"]))]))
    for i,(v,via,w) in points.items():
        p=vec(v["reference"])
        ds=sorted((math.dist(p,vec(s["site"]))**2,k) for k,s in slots.items())
        weights={k:(ds[4][0]-d)/(float(meta["length"])**2*.0036+d) for d,k in ds[:4]}
        total=sum(weights.values())
        check(total>1e-7,weights)
        err=max(abs(weights.get(k,0)/total-w.get(k,0)) for k in slots)
        print(i,"rest world",p,"nearest hull",nearest(p,hulls),"nearest 5 sites (m)",
              [(names[k],round(math.sqrt(d),5)) for d,k in ds[:5]],"weight max abs error",err)
        check(err<.0001,"death replay mismatch")
        for a in via.values():
            close(vec(a["copy"]),p)
            close(vec(a["source"]),p)
    for label in ("pickup","pad"):
        head,m,s,h,pts=read(folder,label,report)
        check(set(pts)==set(points) and m["mesh"]==meta["mesh"] and [s[k]["name"] for k in range(15)]==names
              and int(head["frame"])>int(start["frame"]),label)
        lines=(folder/(label+".pair.txt")).read_text(encoding="utf-8-sig").splitlines()
        for j,line in enumerate(lines):
            if line.startswith("vertex=") and int(row(line)["vertex"]) in pts:
                v=pts[int(row(line)["vertex"])][0]
                check(v["weights"]==row(line)["weights"],"RP01 influence mismatch")
                close(vec(v["reference"]),vec(row(lines[j+2])["baked"]))
                close(vec(v["source"]),vec(row(lines[j+1])["source"]))
        for i,(v,via,w) in pts.items():
            check(w==points[i][2] and v["rest"]==points[i][0]["rest"],i)
            src=vec(v["source"])
            vis=vec(v["reference"])
            print(label,i,"source Y/hull",round(src[1],5),nearest(src,h),
                  "baked Y/hull",round(vis[1],5),nearest(vis,h))
            print("  slot, weight, source Y, copied Y, source gap to own shape, weighted Y change")
            for k,a in w.items():
                p=vec(via[k]["source"])
                q=vec(via[k]["copy"])
                print(" ",names[k],*(round(x,5) for x in (a,p[1],q[1],gap(p,h[k]),a*(q[1]-p[1]))))
            if i in (2819,2984):
                left={k:a for k,a in w.items() if names[k].endswith("_L")}
                left={k:a/sum(left.values()) for k,a in left.items()}
                print("  left-only Y source/copy",*(round(blend(via,key,left)[1],5) for key in ("source","copy")))
    print("RB01 observations checked")


if __name__=="__main__":
    run(Path(sys.argv[1]))
