"""Finite diagnostic. Axis order: tip about initial truck X or Z, then yaw around Y."""
import collections
import itertools
import math
import sys
import time

from compare import runs
from read_fit import LABELS, read
from screen import BASE, TOP, Tree, add, bounds, crossing, fmt, grid, require, sub, truck


def rotate(p,yaw,tip,roll):
    x,y,z=p
    c,s=tip
    y,z=c*y-s*z,s*y+c*z
    c,s=roll
    x,y=c*x-s*y,s*x+c*y
    c,s=yaw
    return c*x+s*z,y,c*z-s*x


def orient(angles):
    return [(math.cos(math.radians(a)),math.sin(math.radians(a))) for a in angles]


def apply(m,p):
    return tuple(sum(m[4*j+i]*p[j] for j in range(3)) for i in range(3))


def data(run):
    folder=BASE/"ReturnHaulChecks"/("20261214-"+run+"-UTC")
    frames=[read(folder/(label+".bdf"),i) for i,label in enumerate(LABELS)]
    require(all(s.key==frames[0].key for s in frames),"identity")
    b=frames[1]
    points=[sub(p,b.com) for p in b.points]
    motion=[]
    for s in frames[2:]:
        # D = R_photo * R_secured^T. Preserve measured COM shift about stock location.
        m=[k for j in range(3) for k in (*apply(s.root,b.root[j:12:4]),0)]
        shift=sub(s.com,b.com)
        require(max(math.dist(add(s.com,apply(m,p)),q) for p,q in zip(points,s.points))<.0001,"motion replay")
        motion.append((m,shift))
    return points,frames[0].faces,motion


def body(points,faces):
    return Tree([(i,(points[a],points[b],points[c])) for i,(a,b,c) in enumerate(faces)])


def support(low,delta):
    return any(abs(x+delta[0])<=1.3 and -2.6<=z+delta[2]<=2.6 for x,y,z in low)


def evaluate(run,mode,shell,width,end):
    points,faces,motion=data(run)
    count=collections.Counter()
    tips=[(0,0)] if mode=="yaw" else [(a,0) for a in (-90,-45,45,90,180)]+[(0,a) for a in (-90,-45,45,90)]
    step=15 if mode=="yaw" else 30
    pitch=.12 if mode=="yaw" else .18
    for tip,roll in tips:
        for yaw in range(0,360,step):
            angles=yaw,tip,roll
            rot=orient(angles)
            moved=[rotate(p,*rot) for p in points]
            lo,hi=bounds(moved)
            xs=grid(-width-lo[0],width-hi[0],pitch)
            zs=grid(-3.1-lo[2],-hi[2],pitch)
            count["rotations"]+=1
            if not xs or not zs:
                continue
            count["contained_angles"]+=1
            low=[p for p in moved if p[1]<=lo[1]+1e-6]
            tree=body(moved,faces)
            other=[]
            for x,z in itertools.product(xs,zs):
                if time.monotonic()>end or count["tests"]>=6000:
                    print(run,mode,"CAPPED",dict(count),flush=True)
                    return
                t=(x,TOP-lo[1],z)
                count["tests"]+=1
                if not support(low,t):
                    count["unsupported"]+=1
                    continue
                if crossing(tree,shell,t):
                    count["cross"]+=1
                    continue
                count["static"]+=1
                if not other:
                    for m,shift in motion:
                        q=[apply(m,p) for p in moved]
                        other.append((body(q,faces),shift))
                evidence=[]
                for b,shift in other:
                    u=add(t,shift)
                    a,c=add(b.lo,u),add(b.hi,u)
                    evidence.append((round((a[1]-TOP)*1000,4),
                                     min(a[0]+width,width-c[0],a[2]+3.1,-c[2])>=0,
                                     bool(crossing(b,shell,u))))
                if count["static"]<=3:
                    print(run,mode,angles,fmt(t),evidence,flush=True)
                if all(inside and not hit for _,inside,hit in evidence):
                    count["moving_shell"]+=1
                    if count["moving_shell"]==1:
                        print("first shell survivor",run,angles,t,evidence,flush=True)
                    if all(gap>=0 for gap,_,_ in evidence):
                        count["moving_top"]+=1
                        if count["moving_top"]==1:
                            print("first top survivor",run,angles,t,evidence,flush=True)
    print(run,mode,dict(count),flush=True)


if __name__=="__main__":
    truck.check_scene()
    mesh=truck.triangles()
    width=max(abs(p[0]) for f in mesh for p in f)
    shell=Tree(list(enumerate(mesh)))
    for mode in ("yaw","tip"):
        for run in runs:
            evaluate(run,mode,shell,width,time.monotonic()+25)
