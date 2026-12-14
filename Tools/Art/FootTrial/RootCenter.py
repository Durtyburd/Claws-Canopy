"""Read-only predictor for the two current Unity text prefabs. No Unity runtime."""
import argparse
import json
import math
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
MODELS = ROOT / "Assets/polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Dinosaurs"
TARGETS = ROOT / "Assets/Prefabs/Prototype"
SPECIES = {"Raptor": ("SmallTarget", "Velociraptor_New"), "TRex": ("TRexTarget", "TRex")}


def check(condition, label):
    if not condition:
        raise ValueError(label)


def documents(text):
    rows = re.findall(r"^--- !u!\d+ &(\d+)(.*?)(?=^--- !u!|\Z)", text, re.M | re.S)
    check(rows and len(dict(rows)) == len(rows) == text.count("--- !u!"), "Unity document IDs")
    return dict(rows)


def field(text, key):
    values = re.findall(r"^  " + re.escape(key) + r": (.+)$", text, re.M)
    check(len(values) == 1, "Expected one " + key)
    return values[0]


def link(text, key):
    return re.match(r"\{fileID: (\d+)", field(text, key))[1]


def vector(text, key):
    axes = "xyzw" if key == "m_LocalRotation" else "xyz"
    values = dict(re.findall(r"([xyzw]): ([^,}]+)", field(text, key)))
    check(set(values) == set(axes), key)
    return tuple(float(values[k]) for k in axes)


def cross(a, b):
    x,y,z = a
    i,j,k = b
    return y*k-z*j, z*i-x*k, x*j-y*i


def apply(transform, tid, overrides, point):
    def get(prop):
        return tuple(overrides.get((tid, prop, axis), value)
                     for axis, value in zip("xyzw", vector(transform, "m_Local"+prop)))
    pos, scale, q = get("Position"), get("Scale"), get("Rotation")
    check(abs(math.hypot(*q)-1)<1e-4 and min(scale)>0, "Unsupported TRS")
    p = tuple(x*s for x,s in zip(point,scale))
    # Unity stores quaternion components in XYZW order. Apply scale before rotation.
    rot = tuple(x/math.hypot(*q) for x in q)
    v = cross(rot[:3],p)
    return tuple(t+x+2*(rot[3]*y+z) for t,x,y,z in zip(pos,p,v,cross(rot[:3],v)))


def transforms(docs):
    return {link(o,"m_GameObject"):tid for tid,o in docs.items() if o.startswith("\nTransform:")}


def predict(species):
    target, model = SPECIES[species]
    text = (TARGETS/(target+".prefab")).read_text(encoding="utf-8-sig")
    path = MODELS/(model+".prefab")
    inner = documents(path.read_text(encoding="utf-8-sig"))
    outer = documents(text)
    guid = re.search(r"^guid: (\w+)",Path(str(path)+".meta").read_text(),re.M)[1]
    instance, = [o for o in outer.values() if o.startswith("\nPrefabInstance:")]
    check("guid: "+guid in field(instance,"m_SourcePrefab"), "Nested prefab")
    parent = re.search(r"m_TransformParent: \{fileID: (\d+)",instance)[1]
    overrides = {(tid,k,axis):float(x) for tid,k,axis,x in re.findall(
        r"target: \{fileID: (\d+), guid: "+guid+r",[^\n]+\n +propertyPath: m_Local(Position|Rotation|Scale)\.([xyzw])\n +value: (\S+)",instance)}
    check(len(overrides)==len(re.findall(r"propertyPath: m_Local(?:Position|Rotation|Scale)\.",instance)),
          "Unsupported nested overrides")
    check(not any("Collider:" in o or "Rigidbody:" in o for o in inner.values()), "Model physics changed")
    hull, = [o for o in outer.values() if "\n  corpseColliders:" in o]
    root = link(hull,"m_GameObject")
    hull_ids = re.findall(r"- \{fileID: (\d+)",hull.split("  corpseColliders:")[1])
    bodies = {link(o,"m_GameObject"):o for o in outer.values() if o.startswith("\nRigidbody:")}
    check(len(hull_ids)==len(bodies)==15 and field(bodies[root],"m_ImplicitCom")=="1","Root body")
    check(all(field(o,"m_Enabled")=="0" for o in outer.values() if "Collider:" in o),"Extra active collider")
    check(all(field(outer[i],"m_IsTrigger")=="0" for i in hull_ids),"Trigger in hull")
    owners = {link(outer[i],"m_GameObject") for i in hull_ids}
    check(len(owners)==15 and set(bodies)-owners=={root},"Expected 14 independently owned shapes")
    shape, = [outer[i] for i in hull_ids if link(outer[i],"m_GameObject") not in bodies]
    check(shape.startswith("\nCapsuleCollider:"),"Root capsule")
    stripped = outer[link(shape,"m_GameObject")]
    gid = link(stripped,"m_CorrespondingSourceObject")
    check(field(inner[gid],"m_Name")=="Root_M","Root bone")
    point = vector(shape,"m_Center")
    print(species, "capsule local", point)
    inner_ids, outer_ids = transforms(inner), transforms(outer)
    tid = inner_ids[gid]
    seen = set()
    for docs,mods,stop in ((inner,overrides,"0"),(outer,{},outer_ids[root])):
        while tid!=stop:
            check(tid not in seen,"Parent cycle")
            seen.add(tid)
            transform = docs[tid]
            go = link(transform,"m_GameObject")
            if docs is inner:
                check(not any("m_CorrespondingSourceObject: {fileID: "+go+"," in outer[b]
                              for b in bodies),"Nested ancestor owns a body")
            else:
                check(go not in bodies,"Outer ancestor owns a body")
            point = apply(transform,tid,mods,point)
            print(" ",field(docs[go],"m_Name"),tuple(round(x,7) for x in point))
            tid = link(transform,"m_Father")
        tid = parent
    check(vector(outer[outer_ids[root]],"m_LocalScale")==(1,1,1),"Root scale")
    precision, = [float(field(o,"positionPrecision")) for o in outer.values() if "\n  positionPrecision:" in o]
    print(" root local m",point,"length m",math.hypot(*point),"position grid m",precision)
    return math.hypot(*point)


def compare(folder, species, predicted):
    def load(peer):
        record = json.loads((folder/(peer+".json")).read_text(encoding="utf-8-sig"))
        row, = [r for r in record["loads"] if r["phase"]=="loaded"]
        check(row["species"]==species and row["secured"] and row["parts"]==15,"Unexpected loaded record")
        return row
    host, guest = load("host"), load("guest")
    check(all(host[k]==guest[k] for k in ("body","receipt","revision","truck")),"Unmatched cargo")
    delta = tuple(guest["center"][k]-host["center"][k] for k in "xyz")
    size = math.hypot(*delta)
    print(" loaded guest minus host m",delta,"length m",size,"observed minus predicted mm",1000*(size-predicted))


if __name__=="__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for species in SPECIES:
        parser.add_argument("--"+species.lower(),type=Path,help="Optional driver-pair directory")
    args = parser.parse_args()
    for species in SPECIES:
        magnitude = predict(species)
        folder = getattr(args,species.lower())
        if folder:
            compare(folder,species,magnitude)
