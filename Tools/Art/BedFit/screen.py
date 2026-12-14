"""Offline one-layer screening. Python standard library. No file writes."""
import csv
import itertools
import json
import math
import re
import sys
from pathlib import Path

sys.dont_write_bytecode = True
TOOLS = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(TOOLS/"Build"),str(TOOLS/"Art/FootTrial")]
import truck_sightlines as truck
import handoff_detail as lh
from truck_sightlines import cross, dot, require

BASE = TOOLS.parent/"Builds/CrewPreview"
RUNS = ("125228-117","125321-582","125338-156")
SLOTS = (-.65,0.,.65)
TOP = 1.6
PROXIES = (("Idle",90),("Idle",150),("Attack",150),("Attack",250))


def add(a,b):
    return a[0]+b[0],a[1]+b[1],a[2]+b[2]


def sub(a,b):
    return a[0]-b[0],a[1]-b[1],a[2]-b[2]


def bounds(points):
    axes = list(zip(*points))
    return tuple(map(min,axes)),tuple(map(max,axes))


def fmt(p):
    return tuple(round(x,4) for x in p)


def rays(mesh,origin,axis):
    hits = []
    for i,u,v,w,det in truck.prepare(mesh,origin):
        a,b,c = dot(u,axis),dot(v,axis),dot(w,axis)
        if min(a*det,b*det,c*det)>=0 and a+b+c:
            hits.append((det/(a+b+c),i))
    return sorted(hits)


def verify_scene(mesh):
    truck.check_scene()
    scene = truck.SCENE.read_text()
    code = (TOOLS.parent/"Assets/Scripts/Recovery/PrototypeWinch.cs").read_text()
    require("(i - 1) * 0.65f, 1.1f, -1.25f" in code,"Slot assumptions changed")
    for name in ("Chassis","Cab front","Wheel collider proxy"):
        objects = scene.split("  m_Name: "+name+"\n")[1:]
        require(len(objects)==(4 if name.startswith("Wheel") else 1),name)
        for obj in objects:
            tr = obj.split("--- !u!4 ",1)[1].split("--- !u!",1)[0]
            def vec(key):
                return tuple(map(float,re.findall(r"[xyzw]: ([^,}]+)",tr.split(key+": {")[1].split("}")[0])))
            p,s = vec("m_LocalPosition"),vec("m_LocalScale")
            require("m_Father: {fileID: 944203685}" in tr,"Truck hierarchy")
            if name.startswith("Wheel"):
                require(max(s)==1 and p[1]==.5 and "m_Radius: 0.5" in obj[:3100],"Wheel support")
                continue
            box = obj.split("BoxCollider:",1)[1].split("--- !u!",1)[0]
            require("m_Enabled: 1" in box and "m_Size: {x: 1, y: 1, z: 1}" in box and
                    "m_Center: {x: 0, y: 0, z: 0}" in box and vec("m_LocalRotation")== (0,0,0,1),name)
            if name=="Chassis":
                require(p==(0,1.3,0) and s==(2.6,.6,5.2),name)
            else:
                require(p==(0,1.85,2.2) and s==(2.6,.7,.4),name)
            print(name,"min/max",fmt(sub(p,tuple(v/2 for v in s))),fmt(add(p,tuple(v/2 for v in s))))
    print("GLB",*[fmt(b) for b in bounds(p for face in mesh for p in face)])
    print("X crossings at y1.61 z-1.25",fmt(x-2 for x,_ in rays(mesh,(-2,1.61,-1.25),(1,0,0))))
    for x in SLOTS:
        surfaces = rays(mesh,(x,1.1,-1.25),(0,1,0))
        view = rays(mesh,(x+6,4.6,-3.25),(-6,-3.5,2))
        print("slot",x,"Y above COM",fmt(1.1+y for y,_ in surfaces),"camera first t/face",view[0])
        print("rear-above-deck Y at Z -1.6",fmt(1.6+y for y,_ in rays(mesh,(x,1.6,-1.6),(0,1,0))))


def measured():
    for run in RUNS:
        path = BASE/("ReturnHaulChecks/20261214-"+run+"-UTC")
        data = json.loads((path/"result.json").read_bytes())
        with (path/"motion.csv").open(newline="") as file:
            rows = {int(r["tick"]):r for r in csv.DictReader(file)}
        photos = [p for p in data["photos"] if p["label"] in ("secured","turn","camp","dock")]
        secured = [r for r in rows.values() if r["secured"]=="True"]
        require(len(photos)==4 and all(r["partsFrozen"]=="15" for r in secured),"Haul data")
        r = rows[photos[0]["tick"]]
        require(r["phase"]=="bed" and float(r["yaw"])==270,"Secured pose")
        low = photos[0]["lowest"]-float(r["y"])
        def root(row):
            x,y,z = [float(row["root"+k])-float(row["com"+k]) for k in "XYZ"]
            return z,y,-x
        print(run,"inside",*[p["insideTruck"] for p in photos],"of",photos[0]["sampled"],
              "local sampled low",round(low,5),"lift to top",round(TOP-low,5),
              "root-COM reel/bed",fmt(root(rows[int(secured[0]["tick"])-1])),fmt(root(r)),
              "peak slot error",max(float(row["slotGap"]) for row in secured))


# Strict interior segment/triangle crossings in either direction. Tangencies,
# coplanar faces and one closed mesh entirely inside another can escape detection.
def pierce(edges,face):
    a,b,c = face
    u,v = sub(b,a),sub(c,a)
    normal = cross(u,v)
    for i,p in enumerate(edges):
        q = edges[i-1]
        w = sub(p,a)
        h = dot(normal,w)
        k = dot(normal,sub(q,a))
        if h*k>=0:
            continue
        t = h/(h-k)
        z = (w[0]+t*(q[0]-p[0]),w[1]+t*(q[1]-p[1]),w[2]+t*(q[2]-p[2]))
        j = dot(cross(z,v),normal)
        l = dot(cross(u,z),normal)
        if j>0 and l>0 and j+l<dot(normal,normal):
            return add(a,z)
    return None


class Tree:
    def __init__(self,faces):
        self.lo,self.hi = bounds(p for _,f in faces for p in f)
        self.count = len(faces)
        self.children = ()
        if len(faces)<=4:
            self.faces = [(i,f,*bounds(f)) for i,f in faces]
        else:
            k = max(range(3),key=lambda n:self.hi[n]-self.lo[n])
            faces.sort(key=lambda row:sum(p[k] for p in row[1]))
            m = len(faces)//2
            self.children = Tree(faces[:m]),Tree(faces[m:])


def apart(a,b,c,d,t):
    return (a[0]+t[0]>d[0] or b[0]+t[0]<c[0] or a[1]+t[1]>d[1] or b[1]+t[1]<c[1] or
            a[2]+t[2]>d[2] or b[2]+t[2]<c[2])


def crossing(a,b,t):
    if apart(a.lo,a.hi,b.lo,b.hi,t):
        return None
    if a.children or b.children:
        split = a.count>=b.count
        for child in (a if split else b).children:
            result = crossing(child,b,t) if split else crossing(a,child,t)
            if result:
                return result
    else:
        for i,f,lo,hi in a.faces:
            for j,g,c,d in b.faces:
                if apart(lo,hi,c,d,t):
                    continue
                moved = tuple(add(p,t) for p in f)
                p = pierce(moved,g) or pierce(g,moved)
                if p is not None:
                    return i,j,fmt(p)
    return None

def load(pose,step):
    folder = BASE/"LeftHandoffChecks/20261214-080051-512-UTC"
    s = lh.load(folder/f"Raptor-{pose}-Original-Physics-{step}.lh")
    lh.validate(s)
    require(s.sites[0][0]==s.bones[0][0]=="ROOT" and len(s.world)==4988,"Proxy roster")
    center = s.sites[0][1]
    body = [sub(p,center) for p in s.world]
    print(pose,step,"root-COM",fmt(sub(s.bones[0][1],center)))
    return Tree([(i,tuple(body[k] for k in f)) for i,f in enumerate(s.triangles)])


def grid(low,high,spacing):
    if high<low:
        return []
    count = max(1,math.ceil((high-low)/spacing))
    return [low+(high-low)*i/count for i in range(count+1)]


def scan(proxy,trucktree,width,spacing):
    lo,hi = proxy.lo,proxy.hi
    y = TOP-lo[1]
    print("size",fmt(sub(hi,lo)),"lift",round(y-1.1,4),"top",round(y+hi[1],4))
    for x in SLOTS:
        delta = x,y,-1.25
        over = (max(0,-width-lo[0]-x),max(0,hi[0]+x-width),
                max(0,-3.1-lo[2]+1.25),max(0,hi[2]-1.25))
        print("slot",x,"over -X/+X/rear/front",fmt(over),"GLB crossing (cargo,truck,XYZ)",
              crossing(proxy,trucktree,delta),"at current height",crossing(proxy,trucktree,(x,1.1,-1.25)))
    candidates = list(itertools.product(grid(-width-lo[0],width-hi[0],spacing),
                                        grid(-3.1-lo[2],-hi[2],spacing)))
    clear = []
    for lift in (0.,.05,.10):
        free = [(x,y+lift,z) for x,z in candidates if not crossing(proxy,trucktree,(x,y+lift,z))]
        print("grid",len(candidates),"extra lift",lift,"no crossing",len(free),"first",free[:1])
        if not lift:
            clear = free
    return clear


def main():
    require(pierce(((0,0,-1),(0,0,1),(1,0,0)),((-1,-1,0),(1,-1,0),(0,1,0)))==(0.,0.,0.),"Intersection test")
    mesh = truck.triangles()
    verify_scene(mesh)
    measured()
    half = max(abs(p[0]) for face in mesh for p in face)
    shell = Tree(list(enumerate(mesh)))
    high = Tree([(i,f) for i,f in enumerate(mesh) if min(p[1] for p in f)>1.85 and max(p[2] for p in f)<0])
    viable, bodies = [], []
    for name,step in PROXIES:
        proxy = load(name,step)
        bodies.append(proxy)
        print("high rear crossings",*[crossing(proxy,high,(x,TOP-proxy.lo[1],-1.25)) for x in SLOTS])
        for t in scan(proxy,shell,half,.05):
            viable.append((proxy,t))
    pairs = set()
    for i,j in itertools.combinations(range(len(viable)),2):
        a,u = viable[i]
        b,v = viable[j]
        if not crossing(a,b,sub(u,v)):
            pairs.add((i,j))
    triple = next(((i,j,k) for i,j in pairs for k in range(j+1,len(viable))
                   if (i,k) in pairs and (j,k) in pairs),None)
    print("candidates",len(viable),"pairs",len(pairs),"triple witness",triple)
    for dx in (.65,1.30):
        for level in ("current","lifted"):
            def hit(i,j):
                a,b = bodies[i],bodies[j]
                return crossing(a,b,(dx,b.lo[1]-a.lo[1] if level=="lifted" else 0,0)) is not None
            print("body intersections",dx,level,"rows left, columns right",
                  *["".join("X" if hit(i,j) else "." for i in range(len(bodies))) for j in range(len(bodies))])


if __name__=="__main__":
    main()
