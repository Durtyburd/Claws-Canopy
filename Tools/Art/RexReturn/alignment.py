"""Diagnostic only. Rigid/similarity fit of five shape centers to geometric patch centroids."""
import hashlib
import json
import math
import sys
from pathlib import Path
from crosscheck import dot, minus, primitive, distance
from full_rest import assets, binary, check, read, vec, transform

REGIONS={"head":11,"torso":0,"tail":14,"left":3,"right":6}


def region(p):
    x,y,z=p
    if y<.6:
        return "left" if x<0 else "right"
    if z>=4 and y>=2:
        return "head"
    if z<=-4:
        return "tail"
    if abs(z)<=1.5 and y>=2:
        return "torso"
    return "other"


def center(points):
    return tuple(sum(a)/len(a) for a in zip(*points))


def local(p):
    x,y,z=p
    return z-40,y-.2356,30-x


def rotate(q,p):
    w,x,y,z=q
    return tuple(dot(r,p) for r in (
        (1-2*(y*y+z*z),2*(x*y-w*z),2*(x*z+w*y)),
        (2*(x*y+w*z),1-2*(x*x+z*z),2*(y*z-w*x)),
        (2*(x*z-w*y),2*(y*z+w*x),1-2*(x*x+y*y))))


def fit(a,b,scale):
    # Horn's quaternion solution with a positive spectral shift for power iteration.
    u,v=center(a),center(b)
    x=[minus(p,u) for p in a]
    y=[minus(p,v) for p in b]
    (aa,ab,ac),(ba,bb,bc),(ca,cb,cc)=[[dot(i,j) for j in zip(*y)] for i in zip(*x)]
    n=((aa+bb+cc,bc-cb,ca-ac,ab-ba),(bc-cb,aa-bb-cc,ab+ba,ac+ca),
       (ca-ac,ab+ba,bb-aa-cc,bc+cb),(ab-ba,ac+ca,bc+cb,cc-aa-bb))
    shift=max(sum(map(abs,row)) for row in n)
    q=(1.,0.,0.,0.)
    for _ in range(2000):
        t=[dot(row,q)+shift*r for row,r in zip(n,q)]
        step=tuple(r/math.hypot(*t) for r in t)
        if math.dist(q,step)<1e-13:
            break
        q=step
    else:
        raise ValueError("rotation convergence")
    s=sum(dot(rotate(q,p),r) for p,r in zip(x,y))/sum(dot(p,p) for p in x) if scale else 1.
    check(s>0,"scale")
    return q,s,minus(v,[s*k for k in rotate(q,u)])


def move(solution,p):
    q,s,t=solution
    return tuple(s*x+y for x,y in zip(rotate(q,p),t))


def test():
    a=((1,0,0),(0,1,0),(0,0,1),(0,0,0))
    for s in (1.,1.5):
        b=[(2-s*y,3+s*x,4+s*z) for x,y,z in a]
        f=fit(a,b,s!=1)
        check(max(math.dist(move(f,p),q) for p,q in zip(a,b))<1e-8,"known fit")


def stats(values):
    values=sorted(values)
    return tuple(round(values[math.ceil(p*len(values))-1],3) for p in (.5,.95,1.)),sum(d>1 for d in values)


def run(folder):
    test()
    skin,names,_=assets()
    head,meta,slots,hulls,_=read(folder,"death",json.loads((folder/"result.json").read_bytes()))
    world,rest,donors=binary(folder/"death.rest.bin",head,meta,names)
    check(all(donors),"donor roster")
    for p in rest:
        check(math.dist(p,local(transform(world,p)))<.00001,"stage frame")
    shapes=[(local(vec(hulls[k]["A"])),local(vec(hulls[k]["B"])),float(hulls[k]["radius"])) for k in range(15)]
    sites=[local(transform(m,(0,0,0))) for m in donors]
    # Group by authored position so coincident seam vertices stay in a single fold.
    groups={}
    for p,base in zip(rest,skin["positions"]):
        key=tuple(round(x,4) for x in base)
        groups.setdefault(key,[]).append(p)
    train={k:[] for k in REGIONS}
    held={k:[] for k in (*REGIONS,"other")}
    for key,points in groups.items():
        p=center(points)
        k=region(p)
        # Spatial 25 cm blocks, deterministic one-third holdout.
        tile=tuple(math.floor(x*4) for x in key)
        if int(hashlib.sha256(str(tile).encode()).hexdigest(),16)%3==0:
            held[k].append(p)
        elif k in train:
            train[k].append(p)
    a=[center(shapes[i][:2]) for i in REGIONS.values()]
    b=[center(train[k]) for k in REGIONS]
    print("groups",len(groups),"train/held and fit targets")
    for k,p,q in zip(REGIONS,a,b):
        print(k,len(train[k]),len(held[k]),"shape",p,"target",q,"delta",minus(q,p))
    for i,j in ((0,2),(3,4)):
        print("span",list(REGIONS)[i],list(REGIONS)[j],math.dist(a[i],a[j]),math.dist(b[i],b[j]))
    for k,i in REGIONS.items():
        patch=held[k]
        length=max(math.dist(p,q) for p in patch for q in patch)
        u,v,r=shapes[i]
        extent=math.dist(u,v)+2*r
        print("diameter",k,length,extent,"single shape lower bound",max(0,(length-extent)*.5))
    for key,j in (("left","Toes_L"),("right","Toes_R")):
        print("toe to training centroid",key,minus(center(train[key]),sites[names.index(j)]))
    for name,f in (("original",((1,0,0,0),1.,(0,0,0))),("rigid",fit(a,b,False)),("uniform",fit(a,b,True))):
        print(name,"rotation degrees",math.degrees(2*math.acos(f[0][0])),"scale",f[1],"translation",f[2],
              "fit rms",math.sqrt(sum(math.dist(move(f,p),q)**2 for p,q in zip(a,b))/len(a)))
        shifted=[(move(f,u),move(f,v),r*f[1]) for u,v,r in shapes]
        print("bottom Y",min(min(u[1],v[1])-r for u,v,r in shifted))
        solids=[primitive(*h) for h in shifted]
        pivots=[move(f,p) for p in sites]
        all_gaps=[]
        for k,points in held.items():
            gaps=[min(distance(p,h) for h in solids) for p in points]
            all_gaps.extend(gaps)
            print(k,"any hull",stats(gaps),"nearest donor",stats([min(math.dist(p,q) for q in pivots) for p in points]))
            if k in REGIONS:
                own=solids[REGIONS[k]]
                offset=minus(center(train[k]),own[0])
                centered=(tuple(x+y for x,y in zip(own[0],offset)),*own[1:])
                print(" named hull",stats([distance(p,own) for p in points]),
                      "independently centered",stats([distance(p,centered) for p in points]))
        print("all held",len(all_gaps),stats(all_gaps))


if __name__=="__main__":
    run(Path(sys.argv[1]))
