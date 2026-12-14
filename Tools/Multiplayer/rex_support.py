"""Offline fixed-pose support study. Python 3.10 + NumPy. See rex_support.md."""
import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path
import math

import numpy as np

from tow_pose import read, require


def matrix(a):
    return np.vstack((np.reshape(a, (3, 4)), [0., 0., 0., 1.]))


def apply(m, p):
    return p @ m[:3, :3].T + m[:3, 3]


def region(name):
    if name.startswith("Head"):
        return "head"
    if name.startswith("Neck"):
        return "neck"
    if name.startswith("Tail"):
        return "tail"
    if name.endswith(("_L", "_R")):
        return "leg" + name[-2:]
    return "trunk"


def designs(s):
    root = matrix(s.binds[0])
    rest = apply(root, np.asarray(s.rest))
    binds = [matrix(b) @ np.linalg.inv(root) for b in s.binds]
    owners = np.array([slots[np.argmax(w)] for slots, w in s.weights])
    labels = np.array([region(s.names[i]) for i in owners])
    result = {"base": [], "head": [], "compact": [], "broad": []}
    # Reconstruct the opt-in head experiment's axial bands in the cargo rest frame.
    head = s.names.index("Head_M")
    origin = np.linalg.inv(binds[head])[:3, 3]
    z = rest[:, 2] - origin[2]
    end = z.max()
    require(.5 < end < 5, "Bad head extent")
    n = int(np.ceil(end/.5))
    for i in range(n):
        points = rest[np.abs(z-end*(i+.5)/n) <= end*.55/n]
        if len(points):
            center = points.mean(axis=0)
            radius = np.clip(np.linalg.norm(points-center, axis=1).max()+.05, .25, 1.05)
            result["head"].append((head, apply(binds[head], center), radius))
    # Bind only. Deterministic farthest-point seeds then per-link Lloyd iterations.
    for slot, name in enumerate(s.names):
        points = rest[owners == slot]
        require(len(points) > 0, "Unrepresented body " + name)
        centers = [points.mean(axis=0)]
        while len(centers) < 4:
            gaps = np.linalg.norm(points[:, None]-centers, axis=2).min(axis=1)
            if gaps.max() <= .9:
                break
            centers.append(points[gaps.argmax()])
        centers = np.array(centers)
        for _ in range(12):
            ids = np.linalg.norm(points[:, None]-centers, axis=2).argmin(axis=1)
            changed = np.array([points[ids == i].mean(axis=0) for i in range(len(centers))])
            if np.max(np.abs(changed-centers)) < 1e-6:
                break
            centers = changed
        for i, center in enumerate(centers):
            distances = np.linalg.norm(points[ids == i]-center, axis=1)
            for key, percentile, cap in (("compact", 90, .80), ("broad", 98, 1.05)):
                radius = np.clip(np.percentile(distances, percentile)+.025, .12, cap)
                result[key].append((slot, apply(binds[slot], center), radius))
    return result, labels


def bottom(points, a, b, radius):
    """Lowest Y on any solid at each vertex XZ. Infinity for no projected coverage."""
    low = np.full(len(points), np.inf)
    for start, end, r in zip(a, b, radius):
        dx, dy, dz = end-start
        x, z = points[:, 0]-start[0], points[:, 2]-start[2]
        h = dx*dx + dz*dz
        if h < 1e-15:
            t = float(dy < 0)
        else:
            mid = (x*dx + z*dz)/h
            rem = r*r - (x-dx*mid)**2 - (z-dz*mid)**2
            t = np.clip(mid - dy*np.sqrt(np.maximum(0, rem)/(h*(h+dy*dy))), 0, 1)
        q = r*r - (x-dx*t)**2 - (z-dz*t)**2
        y = start[1] + dy*t - np.sqrt(np.maximum(0, q))
        low = np.minimum(low, np.where(q >= 0, y, np.inf))
    return low


def dot(a, b):
    return (a*b).sum(axis=-1)


def point_gap(p, a, b):
    ab = b-a
    t = np.clip(dot(p-a, ab)/np.maximum(dot(ab, ab), 1e-20), 0, 1)
    return np.linalg.norm(p-a-ab*t[:, None], axis=1)


def overlaps(a, b, radii, slots):
    """Segment distance via endpoint projections plus interior line minimum."""
    i, j = np.triu_indices(len(a), 1)
    u, v, w = b[i]-a[i], b[j]-a[j], a[i]-a[j]
    aa, ab, bb, aw, bw = dot(u,u), dot(u,v), dot(v,v), dot(u,w), dot(v,w)
    det = aa*bb - ab*ab
    t = (ab*bw - bb*aw)/np.maximum(det, 1e-15)
    s = (aa*bw - ab*aw)/np.maximum(det, 1e-15)
    interior = (det > 1e-15) & (t >= 0) & (t <= 1) & (s >= 0) & (s <= 1)
    distance = np.where(interior, np.linalg.norm(w+t[:, None]*u-s[:, None]*v, axis=1), np.inf)
    for p, start, end in ((a[i], a[j], b[j]), (b[i], a[j], b[j]),
                          (a[j], a[i], b[i]), (b[j], a[i], b[i])):
        distance = np.minimum(distance, point_gap(p, start, end))
    depth = radii[i]+radii[j]-distance
    mask = (depth > 1e-6) & (slots[i] != slots[j])
    pairs = {tuple(sorted((int(slots[x]), int(slots[y])))) for x, y in zip(i[mask], j[mask])}
    return pairs, depth, mask, j


def added_geometry(f, fit):
    centers = np.array([apply(matrix(f.bodies[j].source), center) for j, center, r in fit])
    return centers, np.array([r for j, center, r in fit])


def sphere_rail(centers, radii, rails):
    return min(float((np.linalg.norm(centers-np.clip(centers, lo, hi), axis=1)-radii).min())
               for lo, hi in rails)


def deck_bottom(f, centers, radii):
    xz = centers[:, (0, 2)] - np.array(f.deck)[[0, 2]]
    delta = np.maximum(0, np.abs(xz)-[f.half_width, f.half_span])
    q = radii**2 - dot(delta, delta)
    return np.where(q >= 0, centers[:, 1]-np.sqrt(np.maximum(0, q)), np.inf).min()

def trimmed(training):
    # Use the first training rest mesh once. Keep all body-local centers fixed.
    ref = training[0]
    fit = designs(ref)[0]["compact"]
    slot = np.array([j for j, _, _ in fit])
    limit = np.array([r for _, _, r in fit])
    distances = np.full((len(fit), len(fit)), np.inf)
    for sweep in training:
        require(sweep.names == ref.names, "Body order changed")
        old = np.array([sh.slot for sh in sweep.shapes])
        for f in sweep.frames:
            centers, _ = added_geometry(f, fit)
            for lo, hi in f.rails:
                gap = np.linalg.norm(centers-np.clip(centers, lo, hi), axis=1)
                limit = np.minimum(limit, gap-.05)
            # Distance to forbidden half-prism below the lowest on-deck vertex.
            world = apply(matrix(f.bodies[0].source), np.array(f.vertices))
            dx, dy, dz = (world-f.deck).T
            over = (np.abs(dx) <= f.half_width) & (np.abs(dz) <= f.half_span)
            bottom_y = world[over, 1].min()-.05 if over.any() else f.deck[1]
            rect = np.maximum(np.abs(centers[:, (0, 2)]-np.array(f.deck)[[0, 2]]) -
                              [f.half_width, f.half_span], 0)
            vertical = np.maximum(centers[:, 1]-bottom_y, 0)
            limit = np.minimum(limit, np.sqrt(dot(rect, rect)+vertical**2)-1e-5)
            for j, h in zip(old, f.supports):
                gap = point_gap(centers, np.array(h.a), np.array(h.b)) - h.radius
                limit = np.minimum(limit, np.where(slot == j, np.inf, gap-1e-5))
            distances = np.minimum(distances, np.linalg.norm(centers[:, None]-centers, axis=2))
    chosen = []
    for i in np.argsort(-limit, kind="stable"):
        if limit[i] < .12:
            continue
        chosen.append((int(slot[i]), fit[i][1], float(limit[i])))
        limit = np.minimum(limit, np.where(slot == slot[i], np.inf, distances[i]-limit[i]-1e-5))
    require(chosen, "No feasible added spheres")
    return chosen



def analyze(paths):
    stats = defaultdict(Counter)
    per = defaultdict(lambda: defaultdict(Counter))
    details, pairs, all_base = {}, defaultdict(set), set()
    sweeps = [read(path) for path in paths]
    require(len(sweeps) == 4 and all(s.names == sweeps[0].names for s in sweeps),
            "Expected matching body order")
    all_fit = trimmed(sweeps)
    for s in sweeps:
        require(not s.head_fit and s.direction not in details, "Expected distinct baselines")
        fits, labels = designs(s)
        training = [a for a in sweeps if a is not s]
        fits["trimmed"] = all_fit
        fits["held"] = trimmed(training)
        count = len(s.shapes)
        slots = np.array([sh.slot for sh in s.shapes])
        detail = details[s.direction] = {}
        for key, fit in fits.items():
            detail[key] = dict(added=len(fit), shapes=[(s.names[i], p.tolist(), float(r)) for i, p, r in fit],
                               below=0, noXZ=0, shallow=0, over5cm=0, maxNoXZ=0, maxShallow=0,
                               addedOverlaps=0, newPairFrames=0, railFrames=0, railSteps=[], overlapFrames=0)
        detail["held"]["trainedOn"] = [a.direction for a in training]
        for f in s.frames:
            world = apply(matrix(f.bodies[0].source), np.array(f.vertices))
            dx, dy, dz = (world - f.deck).T
            over = (np.abs(dx) <= f.half_width) & (np.abs(dz) <= f.half_span)
            below = over & (dy < 0)
            pts, regions = world[below], labels[below]
            depths = -dy[below]
            a = np.array([h.a for h in f.supports])
            b = np.array([h.b for h in f.supports])
            r = np.array([h.radius for h in f.supports])
            base_pairs, base_depth, base_mask, _ = overlaps(a, b, r, slots)
            all_base.update(base_pairs)
            base = bottom(pts, a, b, r) if len(pts) else None
            for key, fit in fits.items():
                row = stats[key]
                row["frames"] += 1
                info = detail[key]
                if fit:
                    c, rad = added_geometry(f, fit)
                    rail = sphere_rail(c, rad, f.rails)
                    info["railMin"] = min(info.get("railMin", math.inf), rail)
                    row["railIntersections"] += int(rail <= 0)
                    info["railFrames"] += int(rail <= 0)
                    if rail <= 0:
                        info["railSteps"].append(f.step)
                    low = deck_bottom(f, c, rad)
                    if np.isfinite(low) and over.any():
                        row["comparable"] += 1
                        extra = float(world[over, 1].min()-low)
                        row["overshootMax"] = max(row["overshootMax"], extra)
                        row["overshootFrames"] += int(extra > .05)
                        info["overshootMax"] = max(info.get("overshootMax", 0.), extra)
                    elif np.isfinite(low) and low < f.deck[1]:
                        row["earlyOrLate"] += 1
                    union, d, mask, j = overlaps(np.vstack((a, c)), np.vstack((b, c)),
                                                 np.r_[r, rad], np.r_[slots, [i for i, p, radius in fit]])
                    mask &= j >= count
                    novel = union - base_pairs
                    pairs[key].update(novel)
                    row["newBodyPairFrames"] += len(novel)
                    row["anyNewBodyPairs"] += bool(novel)
                    row["maxNewBodyPairs"] = max(row["maxNewBodyPairs"], len(novel))
                    info["addedOverlaps"] += int(mask.sum())
                    info["newPairFrames"] += len(novel)
                    info["overlapFrames"] += int(mask.any())
                else:
                    d, mask = base_depth, base_mask
                row["differentBodyShapePairs"] += int(mask.sum())
                row["maxOverlap"] = max(row["maxOverlap"], float(d[mask].max(initial=0)))
                if not len(pts):
                    continue
                lower = np.minimum(base, bottom(pts, c, c, rad)) if fit else base
                missed = ~np.isfinite(lower)
                short = np.maximum(0, lower-pts[:, 1])
                # Limit the attributed portion to observed depth below the flat plane.
                residual = np.minimum(depths, short)
                info["below"] += len(pts)
                info["noXZ"] += int(missed.sum())
                info["shallow"] += int((~missed & (short > 0)).sum())
                info["over5cm"] += int((residual > .05).sum())
                info["maxNoXZ"] = max(info["maxNoXZ"], float(residual[missed].max(initial=0)))
                info["maxShallow"] = max(info["maxShallow"], float(residual[~missed].max(initial=0)))
                row["posesAbove5cm"] += int(residual.max() > .05)
                row["maxResidual"] = max(row["maxResidual"], float(residual.max()))
                info["maxResidual"] = max(info.get("maxResidual", 0), float(residual.max()))
                for region in np.unique(regions):
                    reg = per[key][str(region)]
                    selected = regions == region
                    no = selected & missed
                    shallow = selected & ~missed & (short > 0)
                    reg["total"] += int(selected.sum())
                    reg["noXZ"] += int(no.sum())
                    reg["shallow"] += int(shallow.sum())
                    reg["shallowOver5cm"] += int((shallow & (residual > .05)).sum())
                    reg["over5cm"] += int((selected & (residual > .05)).sum())
                    for k, which in (("noXZDepth", no), ("shallowDepth", shallow)):
                        reg[k] = max(reg[k], float(residual[which].max(initial=0)))
    for key, row in stats.items():
        row["regions"] = per[key]
        row["bodyPairsNeverInBaseline"] = len(pairs[key]-all_base)
        if key != "base":
            row["minRailGap"] = min(d[key]["railMin"] for d in details.values())
    return dict(summary=dict(stats), trials=details, baselineBodyPairs=len(all_base))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path, help="RexTowPoseChecks/baseline")
    parser.add_argument("--details", action="store_true", help="include body-local fits and per-run extrema")
    options = parser.parse_args()
    paths = sorted(options.folder.glob("*/towPose.bin"))
    require(len(paths) == 4, "Expected four direction folders")
    results = analyze(paths)
    if not options.details:
        del results["trials"]
    print(json.dumps(results, allow_nan=False))
