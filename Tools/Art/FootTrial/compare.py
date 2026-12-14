"""Offline Compy/Raptor hind foot comparison. No import or asset writes."""
import argparse
import collections
import hashlib
import json
import math
from pathlib import Path
import re
import struct
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
from creature_mesh_audit import decode

ASSETS = HERE.parents[2] / "Assets"
TARGETS = {"Raptor": ("SmallTarget", 3), "Compsognathus": ("Resources/CompsognathusTarget", 1)}
ROW = struct.Struct("<4f4I")


def check(ok, message):
    if not ok:
        raise ValueError(message)


def load(species):
    target, length = TARGETS[species]
    prefab = (ASSETS / "Prefabs/Prototype" / (target + ".prefab")).read_text()
    rig = ASSETS / "polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Dinosaurs/Velociraptor_New.prefab"
    guid = re.search(r"guid: (\w+)", Path(str(rig) + ".meta").read_text())[1]
    ids = re.findall(r"fileID: (-?\d+)", prefab.split("  m_Bones:\n")[1].split("  m_")[0])
    sources = dict(re.findall(r"--- !u!4 &(-?\d+) stripped\nTransform:\n  m_CorrespondingSourceObject: \{fileID: (-?\d+), guid: " + guid, prefab))
    blocks = {b.splitlines()[0]: b for b in rig.read_text().split("--- ") if b}
    names = []
    for key in ids:
        block = blocks["!u!4 &" + sources[key]]
        go = re.search(r"m_GameObject: \{fileID: (\d+)", block)[1]
        names.append(re.search(r"m_Name: (.+)", blocks["!u!1 &" + go])[1])
    mid = re.search(r"m_Mesh: \{fileID: 4300000, guid: (\w+)", prefab)[1]
    meta, = [f for f in (ASSETS / "Art/CreatureVisuals").rglob("*.asset.meta") if mid in f.read_text()]
    path = meta.with_suffix("")
    data = decode(path)
    check(not data["invalid"] and len(set(names)) == len(names) == data["bind_count"] == 98, "Check rig")
    return length, names, path, data


def region(mesh, length):
    # Weld exact duplicates logically for connectivity. A toe can cross the
    # centreline, so label the entire ground-connected island by its mean X.
    points = mesh["positions"]
    edges = collections.defaultdict(set)
    for tri in mesh["triangles"]:
        low = [points[i] for i in tri if points[i][1] < .16*length]
        for p in low:
            edges[p].update(low)
    labels = {}
    while edges:
        todo = [next(iter(edges))]
        group = set()
        while todo:
            p = todo.pop()
            if p not in group:
                group.add(p)
                todo.extend(edges.pop(p))
        if min(p[1] for p in group) > .01*length:
            continue
        side = "L" if sum(p[0] for p in group) < 0 else "R"
        check(side not in labels.values() and len(group) >= 150, "Inspect foot components")
        labels.update(dict.fromkeys(group, side))
    check(set(labels.values()) == {"L", "R"}, "Two feet required")
    return {i: labels[p] for i, p in enumerate(points) if p in labels}


def smooth(x, a, b):
    t = min(1, max(0, (x-a)/(b-a)))
    return t*t*(3-2*t)


def propose(mesh, names, labels, length, driver):
    # Retain the silhouette. Give each distal foot a common transform,
    # articulate through the shin and feather into the untouched upper leg.
    rows = {}
    for i, side in labels.items():
        h = mesh["positions"][i][1]/length
        old = dict((j, w) for j, w in zip(mesh["indices"][i], mesh["weights"][i]) if w)
        out = collections.Counter()
        if driver == "Blend":
            # Experimental damping of the long bind-to-ankle lever. Root_M
            # is the animated pelvis. Track loss of stance separately from stretch.
            # Normalized feather bands fitted on the ten recorded poses.
            # A crouched Compy has different leg heights on the two sides.
            start, end, taper = (.02, .14, .10) if length == 3 else (
                (.025, .135, .12) if side == "L" else (.035, .145, .12))
            blend = min(1, max(0, (h-taper)/(.16-taper)))
            anchor = min(1, max(0, (h-start)/(end-start)))
            if side == "L":
                anchor += (1-anchor)*.30
            ankle = .30 if length == 1 and side == "R" else 1
            out = collections.Counter({j: w*blend for j, w in old.items()})
            out[names.index("Root_M")] += (1-blend)*anchor
            out[names.index("Ankle_"+side)] += (1-blend)*(1-anchor)*ankle
            out[names.index("Knee_"+side)] += (1-blend)*(1-anchor)*(1-ankle)
        else:
            blend = smooth(h, .065, .16)
            shin = smooth(h, .04, .095)
            for j, w in old.items():
                out[j] += w*blend
            out[names.index(driver + "_" + side)] += (1-blend)*(1-shin)
            out[names.index("Knee_" + side)] += (1-blend)*shin
        pairs = [(w, j) for j, w in out.items() if w > 0]
        pairs = sorted(pairs, reverse=True)[:4]
        total = sum(w for w, j in pairs)
        pairs += [(0, 0)]*(4-len(pairs))
        rows[i] = ROW.pack(*(w/total for w, j in pairs), *(j for w, j in pairs))
    return rows


def sha(data):
    return hashlib.sha256(data).hexdigest()


def restore(raw, patch):
    check(sha(raw) == patch["trial"], "Wrong trial")
    output = bytearray(raw)
    for offset, old in patch["undo"]:
        output[offset:offset+64] = old.encode("ascii")
    check(sha(output) == patch["source"], "Restoration mismatch")
    return bytes(output)


def write_copy(folder, stem, raw, data, rows):
    check(data["channels"][12:] == [(2, 0, 0, 4), (2, 16, 10, 4)], "Skin layout")
    match, = re.finditer(rb"_typelessdata: ([a-fA-F0-9]+)", raw)
    offset = match.end(1)-64*len(data["positions"])
    check(offset >= match.start(1), "Skin stream")
    trial = bytearray(raw)
    undo = []
    for i, value in rows.items():
        start = offset+64*i
        old = raw[start:start+64].decode("ascii")
        check(ROW.unpack(bytes.fromhex(old)) == data["weights"][i]+data["indices"][i], "Row offset")
        if bytes.fromhex(old) != value:
            trial[start:start+64] = value.hex().encode("ascii")
            undo.append((start, old))
    path = folder / (stem + ".trial")
    inverse = folder / (stem + ".inverse.json")
    with path.open("xb") as file:
        file.write(trial)
    with inverse.open("x") as file:
        json.dump(dict(source=sha(raw), trial=sha(trial), undo=undo), file)
    check(restore(path.read_bytes(), json.loads(inverse.read_text())) == raw, "Roundtrip")
    decoded = decode(path)
    check(not decoded["invalid"], "Weights")
    for field in ("positions", "uv", "triangles", "channels", "bind_count"):
        check(decoded[field] == data[field], field)
    seams = {}
    for i, vertex in enumerate(data["positions"]):
        row = decoded["weights"][i] + decoded["indices"][i]
        check(row == seams.setdefault(vertex, row), "Split seam")
        if i not in rows:
            check(row == data["weights"][i] + data["indices"][i], "Outside mask")
    print(stem, "changed", len(undo), "sha256", sha(trial))
    return decoded


def pose(path, names, count):
    with path.open("rb") as file:
        def read(fmt):
            return struct.unpack("<"+fmt, file.read(struct.calcsize("<"+fmt)))
        magic, frame, time, leap, slots, vertices = read("4siffii")
        check((magic, slots, vertices) == (b"CFT1", len(names), count), "Wrong pose header")
        to_root = read("12f")
        mats = []
        for name in names:
            size, = read("B")
            check(size < 128 and file.read(size).decode() == name, "Wrong bone order")
            mats.append(read("12f"))
        baked = [read("3f") for _ in range(count)]
        check(not file.read(1), "Trailing pose data")
    print(path.stem, "frame", frame, "normalized", round(time, 5), "leap", round(leap, 5))
    return mats, baked, to_root


def transform(m, p):
    x, y, z = p
    return tuple(m[k]*x + m[k+1]*y + m[k+2]*z + m[k+3] for k in (0, 4, 8))


def skin(mesh, matrices):
    out = []
    for p, weights, indices in zip(mesh["positions"], mesh["weights"], mesh["indices"]):
        x = y = z = 0
        for w, j in zip(weights, indices):
            if w:
                a, b, c = transform(matrices[j], p)
                x += a*w
                y += b*w
                z += c*w
        out.append((x, y, z))
    return out


def leap_matrices(path, names, phase):
    """Apply only the world-X PoseLeap offsets to rest, without the run clip."""
    blocks = path.read_text().split("  - e00: ")[1:]

    def pivot(name):
        block = blocks[names.index(name)]
        m = list(map(float, [block.splitlines()[0]] + re.findall(r" e\d\d: (.*)", block)[:15]))
        return tuple(-sum(m[k+j]*m[k+3] for k in (0, 4, 8)) /
                     sum(m[k+j]**2 for k in (0, 4, 8)) for j in range(3))

    def bend(v, origin, angle):
        rad = math.radians(angle)
        c, s = math.cos(rad), math.sin(rad)
        y, z = v[1]-origin[1], v[2]-origin[2]
        return v[0], origin[1]+y*c-z*s, origin[2]+y*s+z*c

    tuck = math.sin(math.pi*phase)
    pitch = -12+22*phase
    chains = {}
    for side, hip, knee in (("L", -24, 37), ("R", -19, 32)):
        h = pivot("Hip_"+side)
        k = bend(pivot("Knee_"+side), h, hip*tuck)
        chains[side] = [(h, hip*tuck), (k, knee*tuck)]
    neck = pivot("Neck1_M")
    head = bend(pivot("Head_M"), neck, pitch*.6)
    matrices = []
    for name in names:
        turns = []
        if name.startswith(("Hip_", "Knee_", "Ankle_", "Toe")):
            turns = chains[name[-1]][:1 if name.startswith("Hip_") else 2]
        elif name.startswith("Tail") and name != "Tail0_M":
            turns = [(pivot("Tail1_M"), -pitch)]
        elif name.startswith(("Neck", "Head", "Jaw", "Eye", "Tongue")) and name != "Neck0_M":
            turns = [(neck, pitch*.6)]
            if not name.startswith("Neck"):
                turns.append((head, pitch*.4))
        translation = (0, 0, 0)
        for center, angle in turns:
            translation = bend(translation, center, angle)
        angle = math.radians(sum(a for _, a in turns))
        c, s = math.cos(angle), math.sin(angle)
        matrices.append((1, 0, 0, 0, 0, c, -s, translation[1], 0, s, c, translation[2]))
    return matrices


def compare(mesh, labels, points):
    faces = []
    for index, tri in enumerate(mesh["triangles"]):
        if not any(i in labels for i in tri):
            continue
        ratios, growth = [], []
        for i, j in zip(tri, tri[1:]+tri[:1]):
            d = math.dist(mesh["positions"][i], mesh["positions"][j])
            new = math.dist(points[i], points[j])
            if d >= .001:
                ratios.append(new/d)
            growth.append(new-d)
        if ratios:
            faces.append((max(ratios), index, min(ratios), max(growth)))
    worst = max(faces)
    print(f"faces={len(faces)} >3x={sum(a>3 for a,*_ in faces)} "
          f"<0.33x={sum(v[2]<1/3 for v in faces)} peak={worst[0]:.2f} face={worst[1]} "
          f"growth={max(v[3] for v in faces):.4f}m")
    return faces


def run(folder, capture):
    for species in TARGETS:
        length, names, path, mesh = load(species)
        raw = path.read_bytes()
        labels = region(mesh, length)
        samples = {"original": mesh}
        for driver in ("Ankle", "Knee", "Blend"):
            rows = propose(mesh, names, labels, length, driver)
            samples[driver] = write_copy(folder, species+"-"+driver, raw, mesh, rows)
        for side in ("L", "R"):
            ids = [i for i, label in labels.items() if label == side and mesh["positions"][i][1] < .04*length]
            bad = sum(any(names[b].startswith("Tail") and w > .01 for b, w in zip(mesh["indices"][i], mesh["weights"][i])) for i in ids)
            print(species, side, "distal", len(ids), "tail>1%", bad)
        if not capture:
            for phase in (.25, .45, .5, .75):
                print("Isolated leap offset on bind pose, phase", phase)
                mats = leap_matrices(path, names, phase)
                for label, data in samples.items():
                    print(label, end=" ")
                    compare(mesh, labels, skin(data, mats))
        if capture:
            for phase in ("Idle", "Walk", "Run", "Leap", "Attack"):
                stem = species+"-"+phase
                mats, baked, root = pose(capture / (stem+".foot"), names, len(mesh["positions"]))
                base = skin(mesh, mats)
                error = max(math.dist(v, w) for v, w in zip(base, baked))
                check(error < .001, f"Wrong mesh or transform: {error}")
                print(f"max reconstruction error={error:.7f}m")
                with (folder/(stem+".csv")).open("x") as csv:
                    csv.write("variant,face,max_ratio,min_ratio,max_growth_m\n")
                    for label, data in samples.items():
                        local = base if label == "original" else skin(data, mats)
                        points = [transform(root, v) for v in local]
                        print(label, end=" ")
                        rows = compare(mesh, labels, local)
                        for high, face, low, growth in rows:
                            csv.write(f"{label},{face},{high:.6f},{low:.6f},{growth:.7f}\n")
                        for side in ("L", "R"):
                            foot = [points[i] for i, s in labels.items() if s == side and mesh["positions"][i][1] < .04*length]
                            print(side, "minY,spanZ", round(min(v[1] for v in foot), 4),
                                  round(max(v[2] for v in foot)-min(v[2] for v in foot), 4), end=" ")
                        print()
        check(raw == path.read_bytes(), "Source changed during test")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", nargs="?", type=Path, help="One GaitChecks capture directory")
    parser.add_argument("--keep", action="store_true", help="retain new private output under Tools/Art/FootTrial")
    args = parser.parse_args()
    check(not HERE.is_relative_to(ASSETS.resolve()), "Cannot run inside Assets")
    if args.keep:
        output = Path(tempfile.mkdtemp(prefix="trial-", dir=HERE))
        print(output)
        run(output, args.capture)
    else:
        with tempfile.TemporaryDirectory(prefix="trial-", dir=HERE) as temp:
            run(Path(temp), args.capture)
        if not args.capture:
            print("Isolated leap offsets only. Actual clip comparisons require a GaitChecks capture.")
