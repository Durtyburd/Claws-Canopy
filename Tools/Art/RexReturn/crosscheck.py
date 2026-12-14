"""Check RFR1 in local coordinates with alternate distance and matrix calculations."""
import json
import math
import sys
from pathlib import Path

from full_rest import assets, binary, check, read, vec


def dot(a,b):
    return math.fsum(x*y for x,y in zip(a,b))


def minus(a,b):
    return tuple(x-y for x,y in zip(a,b))


def distance(p,h):
    m,d,length,r=h
    v=minus(p,m)
    axial=dot(v,d)
    transverse=math.hypot(*(x-axial*y for x,y in zip(v,d)))
    return math.hypot(transverse,max(0,abs(axial)-length))-r


def primitive(a,b,r):
    delta=minus(a,b)
    n=math.hypot(*delta)
    return tuple((x+y)/2 for x,y in zip(a,b)),tuple(x/(n or 1) for x in delta),n/2,float(r)


def run(folder):
    skin,names,static=assets()
    report=json.loads((folder/"result.json").read_bytes())
    head,meta,_,hulls,_=read(folder,"death",report)
    world,rest,donors=binary(folder/"death.rest.bin",head,meta,names)
    check(all(donors),"missing donor")
    # Use known staging axes, independently of matrix multiplication in full_rest.
    def local(p):
        x,y,z=p
        return z-40,y-.2356,30-x
    for a,b in zip(world,((0,0,-1,30),(0,1,0,.2356),(1,0,0,40),(0,0,0,1))):
        check(math.dist(a,b)<1e-6,"stage pose")
    poses=[(static,skin["positions"],vec),(hulls,rest,lambda v:local(vec(v)))]
    sets=[]
    for shapes,vertices,convert in poses:
        primitives=[primitive(convert(h["A"]),convert(h["B"]),h["radius"]) for h in shapes.values()]
        gaps=[min(distance(p,h) for h in primitives) for p in vertices]
        sets.append({i for i,d in enumerate(gaps) if d>1})
        print("counts",*(sum(d>t for d in gaps) for t in (.0001,.5,1.)),"peak",max(gaps),"1927",gaps[1927])
    print("over 1m membership removed/added",len(sets[0]-sets[1]),len(sets[1]-sets[0]))
    products=[]
    for donor,bind in zip(donors,skin["matrices"]):
        columns=list(zip(*bind,(0,0,0,1)))
        products.append([[dot(r,c) for c in columns] for r in donor[:3]])
    errors=[]
    for i,p in enumerate(skin["positions"]):
        active=list(zip(skin["indices"][i],skin["weights"][i]))
        mixed=[[math.fsum(products[k][a][b]*w for k,w in active) for b in range(4)] for a in range(3)]
        predicted=local(tuple(dot(r,(*p,1)) for r in mixed))
        errors.append(math.dist(predicted,rest[i]))
    check(len(errors)==4322 and max(errors)<=.0001,"registration residual")
    print("max local residual m",max(errors),"vertex",errors.index(max(errors)))


if __name__=="__main__":
    run(Path(sys.argv[1]))
