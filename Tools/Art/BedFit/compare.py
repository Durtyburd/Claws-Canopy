"""Overlay actual single-load snapshots offline. Run read_fit.py on each folder first."""
from read_fit import read, LABELS
from screen import BASE, Tree, sub, crossing, grid, truck, fmt, require

runs = ("130318-122","130501-311","130518-711")


def load(run):
    folder = BASE/"ReturnHaulChecks"/("20261214-"+run+"-UTC")
    first = read(folder/"presecure.bdf",0)
    bodies = []
    for i,label in enumerate(LABELS[1:],1):
        s = read(folder/(label+".bdf"),i)
        require(s.key==first.key,"mesh identity")
        points = [sub(p,(-.65,1.1,-1.25)) for p in s.points]
        bodies.append(Tree([(j,tuple(points[k] for k in face)) for j,face in enumerate(first.faces)]))
    return bodies


if __name__=="__main__":
    frames = [load(run) for run in runs]
    for dx in (.65,1.30):
        for lifted in (False,True):
            print(dx,lifted,"left rows, right columns",
                  *["".join("X" if crossing(b[0],a[0],(dx,a[0].lo[1]-b[0].lo[1] if lifted else 0,0))
                            else "." for b in frames) for a in frames])
    mesh = truck.triangles()
    width = max(abs(p[0]) for f in mesh for p in f)
    shell = Tree(list(enumerate(mesh)))
    # Follow up the second pose's ten elevated near misses with observed motion.
    body = frames[1][0]
    for y in (1.65,1.70):
        for x in grid(-width-body.lo[0],width-body.hi[0],.05):
            for z in grid(-3.1-body.lo[2],-body.hi[2],.05):
                t = (x,y-body.lo[1],z)
                if not crossing(body,shell,t):
                    print(fmt(t),"turn camp dock crossings",
                          [bool(crossing(b,shell,t)) for b in frames[1][1:]])
