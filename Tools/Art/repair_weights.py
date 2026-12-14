'''Post-process freshly rebound dinosaur skins once, before Unity import.
Only skin weights and their four indices are edited. No runtime work.
Run without --apply to preview. Rerun after regenerating the source rigs.
'''
import argparse
import collections
import math
import re
import struct
from pathlib import Path
from creature_mesh_audit import decode


def smooth(mesh):
    # Split normals and UV seams duplicate points. Share the same influences
    # there, and diffuse along actual triangles, never across an air gap.
    groups = collections.defaultdict(list)
    points = mesh['positions']
    for i, pos in enumerate(points):
        groups[pos].append(i)
    links = collections.defaultdict(set)
    for face in mesh['triangles']:
        for a, b in zip(face, face[1:] + face[:1]):
            u, v = points[a], points[b]
            if u != v:
                links[u].add(v)
                links[v].add(u)
    field = {}
    for pos, ids in groups.items():
        weights = collections.Counter()
        for i in ids:
            for b, w in zip(mesh['indices'][i], mesh['weights'][i]):
                if w > 0:
                    weights[b] += w / len(ids)
        field[pos] = weights

    def jumps():
        return sum(sum((field[u]-field[v]).values()) > .9
                   for u in links for v in links[u] if u < v)

    before = jumps()
    for _ in range(4):
        result = field.copy()
        for u, neighbors in links.items():
            # Prefer short edges so distant tail and torso pivots cannot
            # dominate a tiny group of adjacent vertices on a folded limb.
            adjacent = [(v, 1/math.dist(u, v)) for v in sorted(neighbors)]
            avg = collections.Counter()
            total = sum(w for _, w in adjacent)
            for v, w in adjacent:
                for bone, influence in field[v].items():
                    avg[bone] += influence * w/total
            mix = min(.8, .25 + sum((field[u]-avg).values())*.7)
            out = collections.Counter()
            for b in sorted(field[u].keys() | avg.keys()):
                out[b] = field[u][b]*(1-mix) + avg[b]*mix
            keep = out.most_common(4)
            scale = sum(w for _, w in keep)
            result[u] = collections.Counter({b:w/scale for b,w in keep})
        field = result
    return before, jumps(), [field[p].most_common(4) for p in points]


def process(path, apply):
    mesh = decode(path)
    before, after, values = smooth(mesh)
    print(path.name[:20], before, '->', after)
    if not apply or before == 0:
        return
    assert not mesh['invalid'] and after < before
    raw = path.read_bytes()
    data = re.search(rb'_typelessdata: ([0-9a-fA-F]+)', raw)
    buf = bytearray.fromhex(data[1].decode())
    channels = mesh['channels']
    assert channels[12:] == [(2,0,0,4), (2,16,10,4)]
    start = len(buf) - 32*len(values)
    for i, weights in enumerate(values):
        old = struct.unpack_from('<4f4I', buf, start+i*32)
        assert old == mesh['weights'][i] + mesh['indices'][i]
        pairs = weights + [(0,0)] * (4-len(weights))
        index, weight = zip(*pairs)
        assert abs(sum(weight)-1)<1e-5 and max(index)<mesh['bind_count']
        struct.pack_into('<4f4I', buf, start+i*32, *weight, *index)
    path.write_bytes(raw[:data.start(1)] + buf.hex().encode() + raw[data.end(1):])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--apply', action='store_true')
    args = parser.parse_args()
    for asset in Path('Assets/Art/CreatureVisuals').rglob('*.asset'):
        if b'm_BindPose:' in asset.read_bytes():
            process(asset,args.apply)
