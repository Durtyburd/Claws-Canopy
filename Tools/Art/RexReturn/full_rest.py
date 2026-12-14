"""Validate RFR1 and report actual death-space shape clearance, with independent live LBS replay."""
import hashlib
import io
import json
import math
import struct
import sys
from pathlib import Path

from bind import read, close
from registration import assets, coverage
from verify_pair import check, vec


def transform(matrix,p):
    return tuple(r[0]*p[0]+r[1]*p[1]+r[2]*p[2]+r[3] for r in matrix[:3])


def binary(path,head,meta,names):
    data=path.read_bytes()
    check(len(data)<60032 and hashlib.sha256(data[:-32]).digest()==data[-32:],"size or SHA256")
    f=io.BytesIO(data[:-32])
    def get(spec):
        layout=struct.Struct("<"+spec)
        return layout.unpack(f.read(layout.size))
    def matrix():
        m=get("16f")
        check(all(map(math.isfinite,m)) and m[3::4]==(0.,0.,0.,1.),"affine")
        return [m[k::4] for k in range(4)]
    check(f.read(4)==b"RFR1","version")
    net,mesh,frame,n=get("Iiii")
    check((net,mesh,frame,n)==(int(head["net"]),int(meta["mesh"]),int(head["frame"]),4322),"snapshot identity")
    world=matrix()
    rest=[get("3f") for _ in range(n)]
    check(all(math.isfinite(x) for p in rest for x in p),"rest values")
    check(get("i")== (len(names),),"bone count")
    matrices=[]
    for expected in names:
        size,=get("B")
        check(size<128 and f.read(size).decode()==expected,"prefab order")
        matches,=get("i")
        if matches!=1:
            print("unresolved",expected,matches)
        matrices.append(matrix() if matches==1 else None)
    check(not f.read(),"trailer")
    print("SHA256 payload",data[-32:].hex(),"skin to world",world)
    return world,rest,matrices


def run(folder):
    skin,names,static=assets()
    report=json.loads((folder/"result.json").read_bytes())
    head,meta,slots,hulls,selected=read(folder,"death",report)
    world,rest,matrices=binary(folder/"death.rest.bin",head,meta,names)
    points=[transform(world,p) for p in rest]
    for i,(v,_,_) in selected.items():
        close(vec(v["rest"]),rest[i])
        close(vec(v["reference"]),points[i])
    for i,s in slots.items():
        if i and matrices[names.index(s["name"])]:
            close(vec(s["source"]),transform(matrices[names.index(s["name"])],(0,0,0)))
    records=coverage(points,{h["name"]:h for h in hulls.values()})
    if "--map" in sys.argv:
        for i,(d,name) in enumerate(records):
            print("death",i,name,d,*points[i],sep=",")
    for i in (2819,2984,934,935,1028,1927):
        print("death",i,rest[i],records[i])
    residual=[]
    for i,(p,indices,weights) in enumerate(zip(skin["positions"],skin["indices"],skin["weights"])):
        if any(w>0 and not matrices[k] for k,w in zip(indices,weights)):
            continue
        parts=[(w,transform(matrices[k],transform(skin["matrices"][k],p)))
               for k,w in zip(indices,weights) if w>0]
        replay=tuple(sum(w*v[j] for w,v in parts) for j in range(3))
        residual.append((math.dist(points[i],replay),i))
    print("donor reconstruction count",len(residual),"max m,vertex",max(residual,default=None),
          "above .1 mm",sum(x>.0001 for x,i in residual))
    print("authored to death max displacement m,vertex",max((math.dist(a,b),i) for i,(a,b) in enumerate(zip(skin["positions"],rest))))


if __name__=="__main__":
    run(Path(sys.argv[1]))
