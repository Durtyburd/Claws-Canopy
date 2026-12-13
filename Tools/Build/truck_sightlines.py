"""Read-only truck visibility comparison. Python 3.9+, no Unity or third-party packages.

Run python Tools/Build/truck_sightlines.py for the report or add --csv for each ray.
Positive yaw looks right. Positive slope raises the nose. Positive down looks below
the world horizon. The slope row also samples a ray parallel to the road plane.
Only the supplied truck mesh participates. A clear ray says nothing about terrain.
Baseline uses world up from the seat. Forward, higher and both are rigid local eyes.
CSV face numbers are zero-based GLB triangles. depth_m is along the camera forward
axis, range_m along the ray. A preclip face lies before the near plane and may
disappear when rendered. Other hits can be normal hood or body visibility.
Example: python Tools/Build/truck_sightlines.py --slope -10 0 10 --yaw -45 0 45
"""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path
import re
import struct
import sys

ROOT = Path(__file__).resolve().parents[2]
MODEL = ROOT / "Assets/Art/ImportedModels/truck.glb"
SCENE = ROOT / "Assets/Scenes/LoggingForestBlockout.unity"
PLAYER = ROOT / "Assets/Scripts/Prototype/PrototypePlayer.cs"
SHA = "53daa12408acc31c5ef6004629fc4bba0b1a618267ec72163e9fcc9df49d0e8b"
SEAT = (-.48, .71, .83)
HEIGHT = 1.65
NEAR = .08
EYES = {"baseline": (-.48, 2.36, .83), "forward": (-.48, 2.36, 1.15),
        "higher": (-.48, 2.46, .83), "both": (-.48, 2.46, 1.15)}
DOWNS = (0, 1, 2, 3, 5, 10, 15, 20, 25, 30)


def require(ok, reason):
    if not ok:
        raise SystemExit("Check inputs before interpreting results: " + reason)


def check_scene():
    """Refuse to silently reuse the fixture when the saved fit or two-sided paint changes."""
    scene = SCENE.read_text(encoding="utf-8")
    anchor = scene.split("  m_Name: Driver feet\n")
    require(len(anchor) == 2, "expected one Driver feet anchor")
    transform = anchor[1].split("--- !u!4 ", 1)[1].split("--- !u!", 1)[0]
    xyz = re.search(r"m_LocalPosition: \{x: (.*?), y: (.*?), z: (.*?)\}", transform)
    require(xyz and tuple(map(float, xyz.groups())) == SEAT, "driver anchor changed")
    visual = scene.split("value: Supplied tow truck visual\n")
    require(len(visual) == 2, "expected one supplied tow truck visual")
    instance = visual[0].rsplit("--- !u!1001 ", 1)[-1]
    parent = re.search(r"m_Father: (.*)", transform)
    require(parent and "m_TransformParent: " + parent[1] in instance, "seat and model parent differ")
    values = dict(re.findall(r"propertyPath: (m_Local\w+\.\w)\s+value: (\S+)", instance))
    for key, expected in (("Scale", (6.2,)*3), ("Position", (0,)*3), ("Rotation", (0,0,0,1))):
        actual = tuple(float(values.get("m_Local" + key + "." + axis, "nan"))
                       for axis in "xyzw"[:len(expected)])
        require(actual == expected, "model " + key + " changed")
    paint = ROOT / "Assets/Art/ForestEnvironment/Materials/TruckPaint.mat"
    for path in (MODEL, paint):
        guid = re.search(r"guid: (\w+)", Path(str(path)+".meta").read_text())
        require(guid and guid[1] in instance, "visual reference changed: " + path.name)
    mat = paint.read_text()
    require(all(re.search(rf"{prop}: 0\s", mat) for prop in ("_Cull", "_Surface")), "paint changed")
    source = re.sub(r"\s+", "", PLAYER.read_text())
    truck = re.sub(r"\s+", "", (ROOT / "Assets/Scripts/Vehicles/PrototypeTruck.cs").read_text())
    if ("_camera.transform.position=ViewPosition;" in source and
            "DriverViewPosition=>Seat.position+transform.rotation*newVector3(0,1.75f,.32f);" in truck and
            "_camera.nearClipPlane=0.08f;" in source):
        return "both"
    return "baseline" if all(token in source for token in ("_camera.nearClipPlane=0.08f;",
        "_camera.transform.position=transform.position+Vector3.up*EyeHeight;",
        "transform.position=_truck.Seat.position;", "low?0.65f:1.65f;")) else "unmatched"


def triangles():
    """Decode the exact supplied, single-node indexed GLB. glTFast mirrors X."""
    raw = MODEL.read_bytes()
    require(hashlib.sha256(raw).hexdigest() == SHA, "truck.glb changed, recheck layout and baseline")
    length = struct.unpack_from("<I", raw, 12)[0]
    doc = json.loads(raw[20:20+length])
    primitive = doc["meshes"][0]["primitives"][0]

    def read(index, fmt):
        accessor = doc["accessors"][index]
        view = doc["bufferViews"][accessor["bufferView"]]
        start = 28 + length + view["byteOffset"] + accessor.get("byteOffset", 0)
        return struct.iter_unpack("<"+fmt, raw[start:start+view["byteLength"]])

    vertices = [(-6.2*x, 6.2*y, 6.2*z) for x,y,z in read(primitive["attributes"]["POSITION"], "fff")]
    return [(vertices[i], vertices[j], vertices[k]) for i,j,k in read(primitive["indices"], "III")]


def cross(a,b):
    return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])


def dot(a,b):
    return a[0]*b[0] + a[1]*b[1] + a[2]*b[2]


def prepare(mesh, eye):
    # Cramer's rule for a ray through a triangle. Cache the three edge planes
    # through the eye once per viewpoint. Both face orientations are visible.
    planes = []
    for index, tri in enumerate(mesh):
        a,b,c = [(x-eye[0],y-eye[1],z-eye[2]) for x,y,z in tri]
        u,v,w = cross(b,c),cross(c,a),cross(a,b)
        det = dot(a,u)
        if abs(det)>1e-13:
            planes.append((index,u,v,w,det))
    return planes


def cast(planes, ray):
    # The camera-space forward component is one before rotation. Parameter t
    # therefore measures optical depth, including for non-unit corner rays.
    visible = clipped = None
    for index,u,v,w,det in planes:
        a = dot(u,ray)
        if a*det < 0:
            continue
        b = dot(v,ray)
        if b*det < 0:
            continue
        c = dot(w,ray)
        if c*det < 0 or a+b+c == 0:
            continue
        depth = det/(a+b+c)
        if depth < NEAR:
            if clipped is None or depth < clipped[0]:
                clipped = depth,index
        elif visible is None or depth < visible[0]:
            visible = depth,index
    return visible,clipped


def local(point, slope):
    # Inverse truck pitch sends world forward towards local -Y on an uphill.
    x,y,z = point
    angle = math.radians(slope)
    s,c = math.sin(angle),math.cos(angle)
    return x,c*y-s*z,s*y+c*z


def origin(name, slope):
    if name == "baseline":
        # Gameplay puts the controller at the seat, then adds WORLD up.
        return tuple(a+b for a,b in zip(SEAT,local((0,HEIGHT,0),slope)))
    return EYES[name]  # candidate eyes rotate with the truck


def direction(yaw, slope, x=0, y=0):
    # Camera remains world-referenced. x and y are offsets on its unit-depth plane.
    h = math.radians(yaw)
    return local((x*math.cos(h)+math.sin(h), y, math.cos(h)-x*math.sin(h)),slope)


def samples(slope, yaw, fov, aspect):
    for down in DOWNS:
        # Keep camera level. Sweep image rows, preserving the original forward depth.
        yield "down"+str(down), direction(yaw,slope,y=-math.tan(math.radians(down)))
    # At oblique yaw only the longitudinal component climbs the road grade.
    road = -math.degrees(math.atan(math.tan(math.radians(slope))*math.cos(math.radians(yaw))))
    yield "road", direction(yaw,slope,y=-math.tan(math.radians(road)))
    edge = math.tan(math.radians(fov/2))
    for name,x,y in (("TL",-1,1),("TR",1,1),("BL",-1,-1),("BR",1,-1)):
        yield name, direction(yaw,slope,x*edge*aspect,y*edge)


def baseline(mesh):
    expected = {0:None,1:None,2:.103,3:.185,5:.191,10:.209,15:.231,20:.260,25:.272,30:.264}
    planes = prepare(mesh,origin("baseline",0))
    rays = dict(samples(0,0,60,16/9))
    for down,want in expected.items():
        hit,_ = cast(planes,rays["down"+str(down)])
        require((round(hit[0],3) if hit else None) == want, f"baseline differs at {down} degrees")
    for slope in (-10,0,10):
        for yaw in (-90,-45,0,45,90):
            require(abs(dict(samples(slope,yaw,60,16/9))["road"][1]) < 1e-10, "road ray tilt")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--csv",action="store_true",help="one row per ray with face indices and metric depths")
    parser.add_argument("--slope",type=float,nargs="+",default=[0,-10,10])
    parser.add_argument("--yaw",type=float,nargs="+",default=[0,-30,30,-45,45,-90,90])
    parser.add_argument("--vfov",type=float,default=60)
    parser.add_argument("--aspect",type=float,default=16/9)
    args = parser.parse_args()
    require(0<args.vfov<180 and 0<args.aspect<100 and all(abs(s)<90 for s in args.slope)
            and all(math.isfinite(y) for y in args.yaw), "invalid projection or angle")
    current = check_scene()
    if current == "unmatched":
        print("WARNING: player source differs. Comparisons use fixed reference poses.", file=sys.stderr)
    mesh = triangles()
    baseline(mesh)
    writer = csv.writer(sys.stdout,lineterminator="\n")
    if args.csv:
        writer.writerow("eye slope_deg yaw_deg sample depth_m range_m face preclip_depth_m preclip_face".split())
    else:
        print(f"{len(mesh)} faces | source pose: {current} | baseline verified | vertical FOV {args.vfov:g} | aspect {args.aspect:g}")
        print("Depth in metres. . = no truck surface beyond near clip. * = surface also inside 8 cm.")
        print("Truck-local eyes at level (x,y,z):", EYES)
        print("Each row is a world-level view. Road is slope-parallel. TL TR BL BR are screen corners.")
        print("eye       slope   yaw", *(f"{s:>7}" for s,_ in samples(0,0,args.vfov,args.aspect)))
    for slope in args.slope:
        for name in EYES:
            planes = prepare(mesh,origin(name,slope))
            for yaw in args.yaw:
                row = []
                for label,ray in samples(slope,yaw,args.vfov,args.aspect):
                    hit,clip = cast(planes,ray)
                    if args.csv:
                        writer.writerow([name,slope,yaw,label,
                            round(hit[0],6) if hit else "",round(hit[0]*math.sqrt(dot(ray,ray)),6) if hit else "",
                            hit[1] if hit else "",round(clip[0],6) if clip else "",clip[1] if clip else ""])
                    else:
                        row.append((f"{hit[0]:.3f}" if hit else ".")+("*" if clip else ""))
                if not args.csv:
                    print(f"{name:<8} {slope:6g} {yaw:5g}", *(f"{v:>7}" for v in row))


if __name__ == "__main__":
    main()
