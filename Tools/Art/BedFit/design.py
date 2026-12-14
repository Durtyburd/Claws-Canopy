"""Offline only. Fixed layouts, convex footprint widths and same-camera projections."""
import functools
import itertools
import math
import struct
from types import SimpleNamespace

from rotation import runs, data, body, rotate, orient, TOP, truck, add, sub, crossing, Tree, fmt, bounds
from read_fit import read, transform, require
from screen import BASE
from visibility import depth, W, H

IDS=(*runs,"152222-571")
HOME=BASE/"ReturnHaulChecks"/"20261214-152222-571-UTC"


def half(pts):
    out=[]
    for x,z in pts:
        while len(out)>=2:
            a,b=out[-2:]
            if (b[0]-a[0])*(z-a[1])>(b[1]-a[1])*(x-a[0]):
                break
            out.pop()
        out.append((x,z))
    return out[:-1]


def narrow(points):
    q=sorted(set((x,z) for x,y,z in points))
    hull=half(q)+half(q[::-1])
    choices=[]
    for a,b in zip(hull,hull[1:]+hull[:1]):
        yaw=(math.degrees(math.atan2(b[1]-a[1],b[0]-a[0]))+180)%180-90
        rot=orient((yaw,0,0))
        lo,hi=bounds(rotate((x,0,z),*rot) for x,z in hull)
        choices.append((hi[0]-lo[0],hi[2]-lo[2],yaw))
    return min(choices)


def camera():
    magic,tick,frame,net,mesh,_,_,*v=struct.unpack("<4siiIiii51f",(HOME/"secured.view").read_bytes())
    b=read(HOME/"secured.bdf",1)
    require(magic==b"BV01" and tick==b.tick and (net,mesh)==b.key[:2] and tuple(v[32:48])==b.world,"BV01")
    def project(p):
        q=transform(v[:16],transform(b.world,p))
        x,y,z=transform(v[16:32],q)
        w=sum(a*c for a,c in zip(v[19:32:4],(*q,1)))
        require(w>0 and -w<z<w and abs(x)<w and abs(y)<w,"out of view")
        return (1+x/w)*W/2,(1-y/w)*H/2,1/w
    return project


def main():
    truck.check_scene()
    glb=truck.triangles()
    project=camera()
    shell=Tree(list(enumerate(glb)))
    truck_depth=depth(glb,project)
    poses=[data(run) for run in IDS]
    require(all(f==poses[0][1] for _,f,_ in poses),"Raptor topology")
    widths=[]
    for run,(p,_,_) in zip(IDS,poses):
        a,b=bounds(p)
        widths.append(narrow(p))
        print(run,"XYZ",fmt(sub(b,a)),"minimum width,length,yaw",fmt(widths[-1]))
    idx=min(range(len(poses)),key=lambda k:widths[k][0])
    require(idx==1,"recheck compact witness")

    @functools.lru_cache(None)
    def place(mode,i,x):
        points,faces,_=poses[i]
        if mode=="stock":
            t=x,1.1,-1.25
        elif mode=="known":
            r=orient((75,0,0))
            points=[rotate(p,*r) for p in points]
            t=x,TOP-min(p[1] for p in points),-1.6413732505086396
        else:
            if mode=="compact":
                r=orient((widths[i][2],0,0))
                points=[rotate(p,*r) for p in points]
            a,b=bounds(points)
            t=x-(a[0]+b[0])/2,TOP-a[1],-1.55-(a[2]+b[2])/2
        p=[add(q,t) for q in points]
        tree=body(p,faces)
        hit=crossing(tree,shell,(0,0,0))
        pixels=depth((tuple(p[j] for j in f) for f in faces),project)
        exposed={j for j,d in pixels.items() if d>truck_depth.get(j,0)}
        inside=sum(abs(a)<1.3 and 1<b<1.6 and abs(c)<2.6 for a,b,c in p)
        return SimpleNamespace(tree=tree,hit=hit,pixels=pixels,exposed=exposed,inside=inside,t=t)

    @functools.lru_cache(None)
    def pair(a,b):
        return crossing(place(*a).tree,place(*b).tree,(0,0,0))

    def review(mode,xs,choices):
        observations=[]
        for seq in itertools.product(choices,repeat=len(xs)):
            keys=[(mode,i,x) for i,x in zip(seq,xs)]
            group=[place(*key) for key in keys]
            hits=sum(bool(pair(a,b)) for a,b in itertools.combinations(keys,2))
            shell_hits=sum(bool(b.hit) for b in group)
            total=sum(len(b.pixels) for b in group)
            exposed=sum(len(b.exposed) for b in group)
            seen=[sum(all(j==k or b.pixels[n]>other.pixels.get(n,0) or
                          (j<k and b.pixels[n]==other.pixels.get(n,0))
                          for k,other in enumerate(group)) for n in b.exposed) for j,b in enumerate(group)]
            a,c=bounds(v for b in group for v in (b.tree.lo,b.tree.hi))
            excess=max(0,-1.3-a[0],c[0]-1.3)
            observations.append((hits,shell_hits,(total-exposed)/total,(exposed-sum(seen))/total,
                                 sum(seen)/total,c[0]-a[0],excess,sum(b.inside for b in group)))
            if len(choices)==1 or len(xs)==1:
                print(mode,seq,"centers",xs,"skin W/H/L",fmt(sub(c,a)),
                      "shell hit",[(b.hit or (None,None))[1] for b in group],
                      "cross pairs",hits,"visible by body",[(s,len(b.pixels)) for b,s in zip(group,seen)],
                      "chassis vertices",sum(b.inside for b in group))
        print(mode,len(xs),len(observations),"any pair / shell",
              sum(o[0]>0 for o in observations),sum(o[1]>0 for o in observations),
              "min/max: pairs shell truckLost otherLost visible width sideExcess chassis",
              [(round(min(v),4),round(max(v),4)) for v in zip(*observations)])
    for n in (1,2,3):
        lanes=tuple(-1.3+(i+.5)*2.6/n for i in range(n))
        review("stock",(-.65,0,.65)[:n],range(4))
        review("restraint",lanes,range(4))
        review("compact",lanes,[idx])
    review("known",(.20324771963348376,),[idx])
    # Edge-aligned controls keep the compact body bounds inside chassis width.
    inset=1.3-widths[idx][0]/2
    review("compact",(-inset,0,inset),[idx])
    # Same previously clear yaw as the single, translated onto adjacent stock slots.
    for n in (2,3):
        review("known",(-.65,0,.65)[:n],[idx])


if __name__=="__main__":
    main()
