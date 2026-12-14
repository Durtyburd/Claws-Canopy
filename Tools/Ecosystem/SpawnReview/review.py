"""Read-only 04f8297 forest spawn review. Run with python -B review.py."""
import math
import re
import struct
from collections import Counter, defaultdict
from itertools import combinations, product
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
R, I, H, T, C, P = "Raptor Iguanodon Parasaurolophus TRex Compsognathus Pachycephalosaurus".split()
counts = {R: 3, I: 1, H: 3, T: 1, C: 5, P: 2}
length = dict(zip(counts, (3, 10, 9, 12, 1, 3)))
hatches = [(-9.75 + i*1.5, -8.95) for i in range(4)]


def mesh(bank):
    data = (ROOT / f"Assets/Art/ForestEnvironment/{bank}Terrain.asset").read_text()
    def unpack(key, fmt):
        raw = bytes.fromhex(re.search(key + r": (\w+)", data)[1])
        return list(struct.iter_unpack(fmt, raw))
    vertices = unpack("_typelessdata", "<fff20x")
    assert len(vertices) == 4141 and "m_IndexFormat: 0" in data
    grid = defaultdict(list)
    for indices in unpack("m_IndexBuffer", "<HHH"):
        a, b, c = (vertices[i] for i in indices)
        u, v = ([q-p for p, q in zip(a, pt)] for pt in (b, c))
        det = u[0]*v[2]-u[2]*v[0]
        if not det:
            continue
        nx, nz = u[1]*v[2]-u[2]*v[1], u[0]*v[1]-u[1]*v[0]
        up = -det / math.hypot(nx, det, nz)
        for cell in product(*(range(math.floor(min(axis)), math.floor(max(axis))+1)
                              for axis in (list(zip(a,b,c))[0], list(zip(a,b,c))[2]))):
            grid[cell].append((a,u,v,det,up))
    return grid


terrain = mesh("North")
terrain.update(mesh("South"))


def ground(x, z):
    # At a triangle edge report the most permissive shared normal.
    hits = []
    for (ax,ay,az),u,v,det,up in terrain.get((math.floor(x),math.floor(z)), ()):
        f = ((x-ax)*v[2]-(z-az)*v[0])/det
        g = ((z-az)*u[0]-(x-ax)*u[2])/det
        if min(f,g,1-f-g) >= -1e-7:
            hits.append((ay+f*u[1]+g*v[1],up))
    return max(hits, key=lambda hit:hit[1])


def yard(p):
    return math.hypot(max(0,abs(p[0])-18), max(0,abs(p[1]+3)-15))


def hatch(p):
    return min(math.dist(p,h) for h in hatches)


def leader(p):
    x,z = p
    return abs(x)<=118 and (3<=z<=55 or 85<=z<=134)


def fallback():
    scene = (ROOT/"Assets/Scenes/LoggingForestBlockout.unity").read_text()
    points = []
    for field, kinds in (("smallHuntLocations",[R]*3), ("largeHuntLocations",[I]),
                         ("additionalLargeHuntLocations",[H,T])):
        ids = re.findall(r"fileID: (\d+)", re.search(field+r":\n((?:  - .*\n)+)",scene)[1])
        assert len(ids)==len(kinds)
        for kind, index in zip(kinds,ids):
            block = scene.split("--- !u!4 &"+index+"\n")[1].split("--- !u!")[0]
            pos = re.search(r"m_LocalPosition: {x: (.*?), y: (.*?), z: (.*?)}",block)
            points.append((kind,*map(float,pos.groups())))
    return points+[(C,-39,0,39),(P,34,0,108)]


def lattice():
    for bank, zs in (("South",range(3,56)),("North",range(85,135))):
        sites = [(x,z) for x in range(-118,119) for z in zs if x*x+z*z>=1225]
        valid = [p for p in sites if ground(*p)[1]>=.90]
        print(bank, "raw",237*len(zs),"outside 35",len(sites),"normal pass",len(valid))
        print("yard within a 21m roam goal",sum(yard(p)<=21 for p in valid),
              "hatch within 33m white-light range",sum(hatch(p)<=33 for p in valid),
              "camp road footprint",sum(abs(x)<=6.5 and 0<=z<=60 for x,z in valid))
        print("nearest possible by terrain only",[(fn.__name__, min((round(fn(p),2),p) for p in valid))
                                                   for fn in (yard,hatch)])
        if bank=="South":
            # A follower may range 10 m beyond a leader on each axis.
            followers = [(x,z) for x in range(-128,129) for z in range(-7,59)
                         if x*x+z*z>=1225 and ground(x,z)[1]>=.90]
            for fn in (yard,hatch):
                for x,z in sorted(followers,key=fn):
                    homes = [a for a in valid if max(abs(x-a[0]),abs(z-a[1]))<=10
                             and math.dist(a,(x,z))>=2]
                    if homes:
                        print("Compy follower bound",fn.__name__,round(fn((x,z)),2),(x,z),"possible home",homes[0])
                        break


def review():
    fixed = fallback()
    print("Fallback, terrain Y, start minus terrain, normal Y")
    for kind,x,y,z in fixed:
        h,up = ground(x,z)
        print(kind,round(x,3),round(z,3),round(h,3),round(y-h,3),round(up,3))
    print("Fallback pairs <24",[(a[0],b[0],round(math.dist(a[1::2],b[1::2]),2))
                               for a,b in combinations(fixed,2) if math.dist(a[1::2],b[1::2])<24])
    lattice()
    # Accepted by horizontal spacing and terrain normals only. Raptor before Compy.
    a,b,c = (50,30),(74,30),(64,30)
    assert all(ground(*p)[1]>=.9 for p in (a,b,c))
    assert math.dist(a,b)>=24 and math.dist(b,c)<=10
    assert math.dist(a,c)>=max(2,.51*(length[R]+length[C]))
    print("Spacing example: Raptor",a,"Compy home",b,"follower",c,"gap",math.dist(a,c))
    sample = defaultdict(list)
    for path in sorted((ROOT/"Builds").glob("*/GaitChecks/*/states.txt"),key=lambda p:p.parent.name):
        rows = re.findall(r"^spawn (\w+) \(([-.\d]+), ([-.\d]+), ([-.\d]+)\)",path.read_text(),re.M)
        if not rows:
            continue
        print("\n",path.parent.name,len(rows),"rows")
        by = defaultdict(list)
        for k,x,y,z in rows:
            by[k].append((float(x),float(y),float(z)))
            sample[k].append((float(x),float(z)))
        print("count deviations",{k:len(by[k])-n for k,n in counts.items() if len(by[k])!=n})
        print("XZ fallback matches",[(k,p) for k,px,_,pz in fixed for p in by[k]
                                     if math.dist(p[::2],(px,pz))<.01])
        print("outside leader domain",[(k,p[::2]) for k in by for p in by[k] if not leader(p[::2])])
        print("min normal",round(min(ground(x,z)[1] for pts in by.values() for x,y,z in pts),3))
        for k in (H,C,P):
            ps = by[k]
            if len(ps)<2:
                continue
            gaps = [math.dist(a,b) for a,b in combinations(ps,2)]
            homes = [a[::2] for a in ps if leader(a[::2]) and
                     all(max(abs(a[0]-b[0]),abs(a[2]-b[2]))<=10 for b in ps)]
            print(k,"possible homes",homes,"3D min/max",round(min(gaps),2),round(max(gaps),2),
                  "pairs >15",sum(d>15 for d in gaps),"of",len(gaps))
        pairs = [(math.dist(a[::2],b[::2]),k,j,a[::2],b[::2])
                 for (k,ps),(j,qs) in combinations(by.items(),2) for a,b in product(ps,qs)]
        print("closest cross-species",min(pairs,default=None))
        print("same-group spacing violations",[(k,a,b) for k,ps in by.items()
              for a,b in combinations(ps,2)
              if math.dist(a[::2],b[::2]) < (24 if k==R else max(2,1.02*length[k]))-.002])
    print("\nSpecies total unique SW SE NW NE nearest origin/yard/hatch")
    for k,ps in sample.items():
        print(k,len(ps),len(set(ps)),*[sum((x>=0)==east and (z>70)==north for x,z in ps)
            for north,east in product((False,True),repeat=2)],
            *[round(min(map(fn,ps)),2) for fn in (lambda p:math.hypot(*p),yard,hatch)])


if __name__ == "__main__":
    review()
