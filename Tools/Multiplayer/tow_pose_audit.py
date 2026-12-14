"""Offline TOWPOSE1 audit. Run with one or more towPose.bin paths.
Summary JSON lines by default, add --frames to include the per-pose evidence.
The source-only comparison replaces the render pivots by the physics transforms
with identical rest vertices, weights and binds. It does not simulate a new haul.
"""
import argparse
from collections import Counter
import csv
import json
import math
from pathlib import Path
import statistics

from tow_pose import read, require, transform


def blend(matrices, terms):
    x = y = z = 0.
    for j, a, b, c, w in terms:
        m = matrices[j]
        x += m[0]*a + m[1]*b + m[2]*c + m[3]*w
        y += m[4]*a + m[5]*b + m[6]*c + m[7]*w
        z += m[8]*a + m[9]*b + m[10]*c + m[11]*w
    return x, y, z


def terms_for(sweep):
    for rest, (slots, amounts) in zip(sweep.rest, sweep.weights):
        row = []
        for j, w in zip(slots, amounts):
            if w > 0:
                x, y, z = transform(sweep.binds[j], rest)
                row.append((j, x*w, y*w, z*w, w))
        yield row


def outside(p, hull):
    d = tuple(b-a for a, b in zip(hull.a, hull.b))
    v = tuple(x-a for x, a in zip(p, hull.a))
    den = sum(x*x for x in d)
    t = max(0, min(1, sum(a*b for a, b in zip(d, v))/den)) if den else 0
    return math.hypot(*(a-t*b for a, b in zip(v, d))) - hull.radius


def analyze_frame(sweep, f, terms):
    physical = [b.source for b in f.bodies]
    render = [b.pivot for b in f.bodies]
    root = physical[0]
    cx, top, cz = f.deck
    def on(p):
        return abs(p[0]-cx) <= f.half_width and abs(p[2]-cz) <= f.half_span

    def nearest(p):
        gap, i = min((outside(p, h), i) for i, h in enumerate(f.supports))
        h = f.supports[i]
        return dict(index=i, name=sweep.names[sweep.shapes[i].slot], gap=gap,
                    bottomMinusDeck=min(h.a[1], h.b[1])-h.radius-top)

    pivots = [math.dist(transform(root, b.pivot[3::4]), b.source[3::4]) for b in f.bodies]
    peak = None
    on_count = below = source_below = 0
    depth = source_depth = error = drift = 0.
    for i, (baked, weights) in enumerate(zip(f.vertices, terms)):
        copy = blend(render, weights)
        error = max(error, math.dist(baked, copy))
        source = blend(physical, weights)
        world = transform(root, baked)
        drift = max(drift, math.dist(world, source))
        if on(source) and source[1] < top:
            source_below += 1
            source_depth = max(source_depth, top-source[1])
        if on(world):
            on_count += 1
            if world[1] < top:
                below += 1
                if top-world[1] > depth:
                    depth = top-world[1]
                    peak = (i, world, source)
    result = dict(step=f.step, seconds=f.time, depth=depth, below=below, onDeck=on_count,
                  sourceDepth=source_depth, sourceBelow=source_below, maxBakeError=error,
                  maxVertexDrift=drift, maxPivotDrift=max(pivots),
                  pivot=sweep.names[pivots.index(max(pivots))])
    if peak:
        i, p, q = peak
        slots, weights = sweep.weights[i]
        result.update(vertex=i, baked=p, source=q, sourceOverDeck=on(q),
                      sourceDrop=top-q[1], addedDepth=q[1]-p[1], vertexDrift=math.dist(p, q),
                      nearest=nearest(p), sourceNearest=nearest(q),
                      weights={sweep.names[j]: w for j, w in zip(slots, weights) if w})
    return result


def audit(path, frames=False):
    sweep = read(path)
    terms = list(terms_for(sweep))
    rows = [analyze_frame(sweep, f, terms) for f in sweep.frames]
    low = [r for r in rows if r["below"]]
    out = dict(direction=sweep.direction, headFit=sweep.head_fit, poses=len(rows),
               verticesChecked=len(rows)*len(terms), samples=sweep.samples,
               onDeck=sum(r["onDeck"] > 0 for r in rows), below=len(low),
               over5cm=sum(r["depth"] > .05 for r in low),
               sourceOver5cm=sum(r["sourceDepth"] > .05 for r in rows),
               maxBakeError=max(r["maxBakeError"] for r in rows),
               maxPivot=max(r["maxPivotDrift"] for r in rows),
               maxVertexDrift=max(r["maxVertexDrift"] for r in rows),
               worstSourceDepth=max(r["sourceDepth"] for r in rows))
    if low:
        out.update(worst=max(low, key=lambda r: r["depth"]),
                   nearestNames=dict(Counter(r["nearest"]["name"] for r in low)),
                   outside=sum(r["nearest"]["gap"] > 0 for r in low),
                   sameSourceBelow=sum(r["sourceOverDeck"] and r["sourceDrop"] > 0 for r in low),
                   driftDeepens=sum(r["addedDepth"] > 0 for r in low))
        for field, values in (("addedDepth", [r["addedDepth"] for r in low]),
                              ("gap", [r["nearest"]["gap"] for r in low])):
            out[field] = [min(values), statistics.median(values), max(values)]
    trace = Path(path).with_name("tow.csv")
    if trace.exists():
        with trace.open(encoding="utf-8-sig", newline="") as stream:
            csv_rows = list(csv.DictReader(stream))
        require(len(csv_rows) == sweep.samples and all(int(r["step"]) == i for i, r in enumerate(csv_rows)),
                "CSV step mismatch")
        out["maxDepthResidual"] = max(abs(float(csv_rows[r["step"]]["depth_m"])-r["depth"]) for r in rows)
        out["countMismatches"] = sum(int(csv_rows[r["step"]]["below_deck"]) != r["below"] for r in rows)
        out["vertexMismatches"] = sum(int(csv_rows[r["step"]]["deepest_vertex"]) != r["vertex"] for r in low)
        full = max(csv_rows, key=lambda r: float(r["depth_m"]))
        out["fullPeak"] = [int(full["step"]), float(full["depth_m"]), int(full["deepest_vertex"])]
    if frames:
        out["frames"] = rows
    return out


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("files", type=Path, nargs="+")
    parser.add_argument("--frames", action="store_true")
    args = parser.parse_args()
    for path in args.files:
        print(json.dumps(audit(path, args.frames), allow_nan=False), flush=True)
