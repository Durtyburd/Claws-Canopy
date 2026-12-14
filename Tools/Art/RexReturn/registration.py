"""Static derivative vs authored idle-zero primitives, separate from RB01 runtime evidence."""
import json
import math
import re
import struct
import sys
from pathlib import Path

from verify_pair import check, gap, vec
from bind import read
ART=Path(__file__).resolve().parents[1]
sys.path[:0]=[str(ART),str(ART/"FootTrial")]
import RootCenter as rc
from creature_mesh_audit import decode

ROOT=ART.parents[1]/"Assets"


def assets():
    path,=(ROOT/"Art/CreatureVisuals/SuppliedLargeCreatures").glob("T-Rex_meshes*.asset")
    target=(rc.TARGETS/"TRexTarget.prefab").read_text()
    for asset,field in ((path,"m_Mesh"),(rc.MODELS/"TRex.prefab","m_SourcePrefab")):
        guid=re.search(r"(?m)^guid: ([a-f0-9]+)$",Path(str(asset)+".meta").read_text())[1]
        check(re.search(field+r": \{fileID: -?\d+, guid: "+guid+",",target),"Wrong "+field)
    skin=decode(path)
    outer=rc.documents(target)
    inner=rc.documents((rc.MODELS/"TRex.prefab").read_text())
    renderer,=[o for o in outer.values() if "  m_Bones:" in o]
    names=[]
    for key in re.findall(r"fileID: (\d+)",renderer.split("  m_Bones:")[1].split("  m_")[0]):
        bone=inner[rc.link(outer[key],"m_CorrespondingSourceObject")]
        names.append(rc.field(inner[rc.link(bone,"m_GameObject")],"m_Name"))
    check(len(names)==48 and names[26]=="Head_M" and names[29]=="Jaw_M","Unexpected donor bone order")
    transforms=rc.transforms(outer)
    go=rc.link(renderer,"m_GameObject")
    while rc.field(outer[go],"m_Name")!="TRexTarget":
        tr=outer[transforms[go]]
        check(rc.vector(tr,"m_LocalPosition")== (0,0,0) and rc.vector(tr,"m_LocalScale")== (1,1,1)
              and rc.vector(tr,"m_LocalRotation")== (0,0,0,1),"renderer TRS")
        go=rc.link(outer[rc.link(tr,"m_Father")],"m_GameObject")
    matrices=path.read_text().split("  - e00: ")[1:]
    check(len(matrices)==len(names)==len(set(names))==48,"bind count")
    inverse={}
    skin["matrices"]=[]
    scales={}
    for name,s in zip(names,matrices):
        values=list(map(float,[s.splitlines()[0]]+re.findall(r" e\d\d: (.*)",s)[:15]))
        rows=[values[i:i+4] for i in (0,4,8)]
        skin["matrices"].append(rows)
        q=sum(x*x for x in rows[0][:3])
        for i,a in enumerate(rows):
            for j,b in enumerate(rows):
                check(abs(sum(x*y for x,y in zip(a[:3],b[:3]))/q-(i==j))<1e-5,"nonuniform scale")
        scales[name]=q**-.5
        inverse[name]=lambda p,m=rows,d=q: tuple(sum(row[i]*(x-row[3]) for row,x in zip(m,p))/d for i in range(3))
    print("bone scale",min(scales.values()),max(scales.values()))
    hull,=[o for o in outer.values() if "\n  corpseColliders:" in o]
    shapes={}
    for key in re.findall(r"- \{fileID: (\d+)",hull.split("  corpseColliders:")[1]):
        c=outer[key]
        name=rc.field(inner[rc.link(outer[rc.link(c,"m_GameObject")],"m_CorrespondingSourceObject")],"m_Name")
        center=rc.vector(c,"m_Center")
        r=float(rc.field(c,"m_Radius"))
        offset=[0.,0.,0.]
        if c.startswith("\nCapsuleCollider:"):
            offset[int(rc.field(c,"m_Direction"))]=max(0,float(rc.field(c,"m_Height"))/2-r)
        else:
            check(c.startswith("\nSphereCollider:"),"unknown primitive")
        a,b=[inverse[name]([x+sign*y for x,y in zip(center,offset)]) for sign in (-1,1)]
        shapes[name]=dict(A=str(a),B=str(b),radius=r*scales[name],name=name)
    check(len(shapes)==15,"hull count")
    return skin,names,shapes


def glb(points):
    with (ROOT/"Art/ImportedModels/trex.glb").open("rb") as f:
        f.read(12)
        n,kind=struct.unpack("<2I",f.read(8))
        doc=json.loads(f.read(n))
        f.read(8)
        data=f.read()
    node,=doc["nodes"]
    check(set(node)=={"mesh","name"},"GLB transform")
    prim,=doc["meshes"][node["mesh"]]["primitives"]
    a=doc["accessors"][prim["attributes"]["POSITION"]]
    v=doc["bufferViews"][a["bufferView"]]
    check(a["count"]==len(points)==4322 and a["type"]=="VEC3" and a["componentType"]==5126 and v.get("byteStride",12)==12,"GLB positions")
    raw=list(struct.iter_unpack("<3f",data[v["byteOffset"]:v["byteOffset"]+v["byteLength"]]))
    check(len(raw)==len(points),"GLB vertex count")
    print("GLB -> derivative (-Z,Y,-X)*12 max error m",max(math.dist(p,(-12*z,12*y,-12*x)) for p,(x,y,z) in zip(points,raw)))


def bounds(points):
    return tuple((round(min(a),5),round(max(a),5)) for a in zip(*points))


def coverage(points,hulls):
    labels=list(hulls)
    records=[min((gap(p,h),name) for name,h in hulls.items()) for p in points]
    print("vertex extents",bounds(points))
    print("hull extents",bounds([[x+sign*float(h["radius"]) for x in vec(h[end])] for h in hulls.values() for end in ("A","B") for sign in (-1,1)]))
    for label in [None]+labels:
        group=sorted((d,i) for i,(d,h) in enumerate(records) if label is None or label==h)
        if group:
            print(label or "total",len(group),"outside >0.1mm, >0.5m, >1m",
                  *(sum(d>t for d,i in group) for t in (.0001,.5,1.)),"max",group[-1])
        else:
            print(label,"0 nearest vertices")
    return records


def main(folder):
    skin,names,shapes=assets()
    points=skin["positions"]
    glb(points)
    records=coverage(points,shapes)
    for a,b in ((-6,-5),(5,6)):
        section=[p for p in points if a<=p[2]<=b]
        print("end band",a,b,len(section),bounds(section))
    if "--map" in sys.argv:
        for i,(d,name) in enumerate(records):
            print("static",i,name,d,*points[i],sep=",")
    report=json.loads((folder/"result.json").read_bytes())
    head,meta,slots,actual,selected=read(folder,"death",report)
    x,y,z=vec(slots[0]["source"])
    def local(w):
        a,b,c=vec(w)
        return c-z,b-y,x-a
    for i in (2819,2984,934,935,1028,1927):
        print("authored",i,points[i],records[i],[(names[j],round(w,5)) for j,w in zip(skin["indices"][i],skin["weights"][i])])
        if i in selected:
            v=selected[i][0]
            check(math.dist(local(v["reference"]),vec(v["rest"]))<.00002,"yaw registration")
            print("RB01 rest displacement m",math.dist(points[i],vec(v["rest"])))
    print("RB01 death vs static primitive endpoint displacement m and radius delta")
    for h in actual.values():
        name=h["name"]
        b=shapes[name]
        print(name,min(max(math.dist(local(h[i]),vec(b[j])) for i,j in zip("AB",order)) for order in ("AB","BA")),
              float(h["radius"])-b["radius"])


if __name__=="__main__":
    main(Path(sys.argv[1]))
