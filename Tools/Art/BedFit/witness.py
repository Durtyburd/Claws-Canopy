"""Recheck specified grid samples with full-precision support and two motion assumptions."""
import math

from rotation import runs, data, body, rotate, orient, apply, TOP, truck, add, sub, crossing, Tree, fmt
from screen import rays

CASES=[
    ((30,0,0),-.17373842041760712,-1.325502041636516),
    ((75,0,0),.20324771963348376,-1.6413732505086396),
    ((75,0,0),-.04574003195841492,-1.6829662726902657)]


def audit(run,case,mesh,shell):
    angles,x,z=case
    base,faces,motion=data(run)
    rotated=[rotate(p,*orient(angles)) for p in base]
    width=max(abs(p[0]) for f in mesh for p in f)
    t=(x,TOP-min(p[1] for p in rotated),z)
    print(run,angles,"COM",t)
    for label,(m,d) in zip(("secured","turn","camp","dock"),[(None,(0,0,0))]+motion):
        points=[apply(m,p) for p in rotated] if m else rotated
        b=body(points,faces)
        index=min(range(len(points)),key=lambda i:points[i][1])
        for lever in ([False,True] if m else [False]):
            offset=sub(t,(-.65,1.1,-1.25))
            delta=sub(apply(m,offset),offset) if lever else (0,0,0)
            u=add(add(t,d),delta)
            p=add(points[index],u)
            lo,hi=add(b.lo,u),add(b.hi,u)
            margin=min(lo[0]+width,width-hi[0],lo[2]+3.1,-hi[2])
            lip=min(1.3-abs(p[0]),2.6-abs(p[2]))
            below=rays(mesh,p,(0,-1,0))
            near=[q for q in points if q[1]<=b.lo[1]+.001]
            print(label,lever,"Y mm",round((p[1]-TOP)*1000,6),"cross",crossing(b,shell,u),
                  "XZ margin",round(margin,5),"low",index,fmt(p),"lip",round(lip,4),
                  "down hit",round(below[0][0],5) if below else None,
                  "near 1mm",len(near),"COM lateral min",round(min(math.hypot(q[0],q[2]) for q in near),4))


def footprint(run):
    # A separating plane through the COM excludes support by the skin alone.
    # Yaw and translation preserve the inequality. Include even points off the chassis.
    base,_,_=data(run)
    for tip,roll in [(0,0)]+[(a,0) for a in (-90,-45,45,90,180)]+[(0,a) for a in (-90,-45,45,90)]:
        rot=orient((0,tip,roll))
        points=[rotate(p,*rot) for p in base]
        x,y,z=min(points,key=lambda p:p[1])
        bound=min((a*x+c*z)/math.hypot(x,z) for a,b,c in points if b<=y+.001)
        print("footprint",run,tip,roll,"separation",round(bound,5))


if __name__=="__main__":
    mesh=truck.triangles()
    shell=Tree(list(enumerate(mesh)))
    for run,case in zip(runs,CASES):
        footprint(run)
        audit(run,case,mesh,shell)
    audit(runs[0],((30,-90,0),-.06483468516902324,-.8331743507574672),mesh,shell)
    audit(runs[2],((90,-90,0),.3971153795719147,-1.529102030822209),mesh,shell)
