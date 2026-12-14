"""Read BDF1 from one completed Raptor ReturnHaulChecks run."""
import csv
import hashlib
import io
import json
import math
import struct
import sys
from pathlib import Path
from types import SimpleNamespace

from screen import Tree, bounds, crossing, fmt, require, sub, truck, scan

LABELS = ("presecure","secured","turn","camp","dock")


def read(path, index):
    data = path.read_bytes()
    require(len(data)<=320032 and hashlib.sha256(data[:-32]).digest()==data[-32:], "SHA/size "+str(path))
    stream = io.BytesIO(data[:-32])

    def get(spec):
        s = struct.Struct("<"+spec)
        values = s.unpack(stream.read(s.size))
        require(all(math.isfinite(x) for x in values), "nonfinite")
        return values

    def name():
        size = 0
        for shift in range(0,35,7):
            b, = get("B")
            size |= (b & 127)<<shift
            if b<128:
                require(size<=4096, "name length")
                return stream.read(size).decode()
        raise ValueError("invalid name")

    require(stream.read(4)==b"BDF1","version")
    stage,tick,net,mesh = get("iiIi")
    skin = name()
    n,k = get("ii")
    require(stage==index and n==4988 and 0<k<=60000 and k%3==0 and skin.startswith("Fallen "),"header")
    world,renderer,root = [get("16f") for _ in range(3)]
    com = get("3f")
    parts = [(name(),*get("i?"),get("16f"),get("16f")) for _ in range(15)]
    boxes = [(name(),get("16f"),get("3f"),get("3f")) for _ in range(2)]
    points = [get("3f") for _ in range(n)]
    faces = [] if index else [get("3i") for _ in range(k//3)]
    require(stream.read()==b"" and all(0<=v<n for f in faces for v in f),"topology or trailer")
    ids = tuple((p[0],p[1]) for p in parts)
    require(len(set(ids))==15,"duplicate body")
    return SimpleNamespace(key=(net,mesh,skin,n,k,ids),tick=tick,world=world,renderer=renderer,
                           root=root,com=com,parts=parts,boxes=boxes,points=points,faces=faces)


def transform(m,p):
    return tuple(m[12+i]+sum(m[4*j+i]*p[j] for j in range(3)) for i in range(3))


def relative(m,p):
    # Rigid frames only
    d = sub(p,m[12:15])
    return tuple(sum(m[4*j+i]*d[i] for i in range(3)) for j in range(3))


def main(folder,grid=False):
    report = json.loads((folder/"result.json").read_bytes())
    require(report["complete"] and report["secured"] and not report["error"],"incomplete")
    with (folder/"motion.csv").open(newline="") as file:
        rows = {int(r["tick"]):r for r in csv.DictReader(file)}
    expected = {p["label"]:p["tick"] for p in report["photos"]}
    expected["presecure"] = max(i for i,r in rows.items() if r["phase"]=="reel")
    require(expected["secured"]==expected["presecure"]+25,"bed timing")
    frames = [read(folder/(label+".bdf"),i) for i,label in enumerate(LABELS)]
    truck.check_scene()
    mesh = truck.triangles()
    shell = Tree(list(enumerate(mesh)))
    high = Tree([(i,f) for i,f in enumerate(mesh) if min(p[1] for p in f)>1.85 and max(p[2] for p in f)<0])
    base = frames[0]
    for index,(label,s) in enumerate(zip(LABELS,frames)):
        r = rows[s.tick]
        require(s.tick==expected[label] and s.key==base.key and int(r["net"])==s.key[0]==report["netId"]
                and r["id"]==report["cargoId"] and (not index or s.tick>frames[index-1].tick)
                and sum(p[2] for p in s.parts)==int(r["partsFrozen"])
                and r["secured"]==str(index>0),"tick or identity "+label)
        for prefix,point in (("root",s.root[12:15]),("com",s.com)):
            require(math.dist(transform(s.world,point),[float(r[prefix+k]) for k in "XYZ"])<.0001,"trace "+prefix)
        boxes = []
        for name,m,c,size in s.boxes:
            scales = [math.hypot(*m[j:j+3]) for j in (0,4,8)]
            axes = [x/scales[i//4] if i<12 else x for i,x in enumerate(m)]
            axes[12:15] = transform(m,c)
            boxes.append((name,axes,[a*b for a,b in zip(size,scales)]))
        for m in [s.root]+[box[1] for box in boxes]:
            require(all(abs(sum(m[4*i+a]*m[4*j+a] for a in range(3))-(i==j))<.0001
                        for i in range(3) for j in range(3)),"non-rigid frame")
        body = Tree([(i,tuple(s.points[k] for k in face)) for i,face in enumerate(base.faces)])
        print(label,s.tick,"COM",fmt(s.com),"bounds",fmt(body.lo),fmt(body.hi),
              "shell crossing",crossing(body,shell,(0,0,0)))
        print("max rigidbody/transform pivot gap",max(math.dist(p[3][12:15],p[4][12:15]) for p in s.parts),
              "high rear",crossing(body,high,(0,0,0)),"lifted",crossing(body,high,(0,1.6-body.lo[1],0)))
        for name,m,size in boxes:
            depths = [min(h*.5-abs(x) for x,h in zip(relative(m,p),size)) for p in s.points]
            print(name,"inside >0.1mm",sum(x>.0001 for x in depths),"max signed inset",max(depths))
        print("max displacement after COM translation / root rigid alignment (m)",
              max(math.dist(sub(a,s.com),sub(b,base.com)) for a,b in zip(s.points,base.points)),
              max(math.dist(relative(s.root,a),relative(base.root,b)) for a,b in zip(s.points,base.points)))
        if index==1 and grid:
            points = [sub(p,s.com) for p in s.points]
            scan(Tree([(i,tuple(points[k] for k in f)) for i,f in enumerate(base.faces)]),shell,
                 max(abs(p[0]) for f in mesh for p in f),.05)


if __name__=="__main__":
    main(Path(sys.argv[1]),"--grid" in sys.argv[2:])
