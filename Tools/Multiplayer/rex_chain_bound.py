"""Conservative necessary conditions for a deck-clear Rex render chain.

Read-only. Python 3.10 with NumPy. No correction is applied to a vertex.
Every test allows MORE motion than the specified chain, independently per
vertex, even allowing any rotation axis. Failure is a geometric obstruction.
Passing a necessary condition alone does not establish a feasible solution.
"""
import argparse
import csv
import json
import math
from pathlib import Path

import numpy as np

from rex_support import apply, matrix
from tow_pose import read, require
from tow_pose_audit import outside

PARENT = np.array([-1, 0, 1, 2, 0, 4, 5, 0, 7, 8, 9, 10, 0, 12, 13])
LIMIT = np.array([0, 18, 18, 18, 18, 18, 18, 8, 8, 14, 14, 14, 15, 15, 15])
ANGLES = (0, 5, 10, 15)
PAD = .001
EXPECTED = ("Hip_L Knee_L Ankle_L Hip_R Knee_R Ankle_R Spine1_M Spine2_M "
            "Neck1_M Neck2_M Head_M Tail1_M Tail3_M Tail5_M").split()


def reach_data(s):
    require(s.names[1:] == EXPECTED and not s.head_fit, "Expected baseline Rex")
    bind = np.array([matrix(m) for m in s.binds])
    rest = apply(bind[0], np.array(s.rest))
    bind = bind @ np.linalg.inv(bind[0])
    home = np.linalg.inv(bind)
    weights = np.zeros((len(rest), len(s.names)))
    for i, (slots, amounts) in enumerate(s.weights):
        for j, amount in zip(slots, amounts):
            weights[i, j] += amount
    sums = weights.sum(axis=1, keepdims=True)
    require(np.max(abs(sums-1)) < 1e-6, "Non-unit blend weights")
    weights /= sums
    subtree = weights.copy()
    for i in reversed(range(1, len(PARENT))):
        subtree[:, PARENT[i]] += subtree[:, i]
    # Rotate ancestors first, descendants still neutral. Each downstream
    # contribution moves by <= 2*r*sin(limit/2) about this pivot because
    # it shares all previous ancestor rotations. Sum by triangle inequality.
    reach = np.full(len(rest), PAD)
    for i in range(1, len(PARENT)):
        if i not in (7, 8):
            arm = np.linalg.norm(rest-home[i, :3, 3], axis=1)
            reach += subtree[:, i]*2*arm*np.sin(np.deg2rad(LIMIT[i]+.1)/2)
    return rest, bind, home, subtree, reach


def escape(v, radius, reach, normal_component, distance):
    # For a unit normal n the best projection of v under a rotation <= a
    # is |v| cos(max(0, angle(v,n)-a)). Add an independent ball for the
    # skin's articulated motion. Invert to obtain a necessary angle.
    denom = np.maximum(radius, 1e-14)
    projection = v[:, normal_component[0]] * normal_component[1]
    theta = np.arccos(np.clip(projection/denom, -1, 1))
    required = (distance-reach)/denom
    return np.where(required > 1, np.inf,
                    np.maximum(0, theta-np.arccos(np.clip(required, -1, 1))))


def certify(neutral, com, deck, half_width, half_span, reach):
    v = neutral-com
    radius = np.linalg.norm(v, axis=1)
    planes = [(1, 1, deck[1]-.05-com[1])]
    for axis, extent in ((0, half_width), (2, half_span)):
        for sign in (-1, 1):
            planes.append((axis, sign, extent + sign*(deck[axis]-com[axis])))
    necessary = np.minimum.reduce([escape(v, radius, reach, (axis, sign), distance)
                                   for axis, sign, distance in planes])
    # A conservative margin in metres to the closest escape half-space
    # after allowing the entire torso chord in any direction.
    gap = np.minimum.reduce([distance-sign*v[:, axis] for axis, sign, distance in planes])-reach
    chord_gap = np.array([gap-2*radius*np.sin(np.deg2rad(a)/2) for a in ANGLES])
    return np.rad2deg(necessary), chord_gap


def surface(vertices, indices):
    a, b, c = vertices[indices].transpose(1, 0, 2)
    area = .5*np.linalg.norm(np.cross(b-a, c-a), axis=1)
    edges = np.array([np.linalg.norm(j-i, axis=1) for i, j in ((a,b), (b,c), (c,a))])
    return area, edges


def analyze(path):
    s = read(path)
    rest, bind, home, subtree, reach = reach_data(s)
    ref = bind[PARENT[1:]] @ home[1:]
    root_shapes = [i for i, h in enumerate(s.shapes) if h.slot == 0]
    require(len(root_shapes) == 1 and s.shapes[root_shapes[0]].name == "Root_M" and
            s.shapes[root_shapes[0]].axis >= 0, "No single torso capsule")
    with path.with_name("tow.csv").open(encoding="utf-8-sig") as stream:
        rows = list(csv.DictReader(stream))
    require(len(rows) == s.samples, "Stale CSV")
    indices = np.array(s.triangles)
    area0, edges0 = surface(rest, indices)
    blocked, counts, margins, angular_ids = [], [], [], []
    metrics = {}
    def peak(key, number):
        metrics[key] = max(metrics.get(key, -math.inf), float(number))

    previous = None
    witness = None
    for f in s.frames:
        source = matrix(f.bodies[0].source)
        skin = np.array([matrix(b.pivot) for b in f.bodies])
        relative = np.linalg.inv(skin[PARENT[1:]]) @ skin[1:]
        delta = np.linalg.inv(ref) @ relative
        offset = np.linalg.norm(relative[:, :3, 3]-ref[:, :3, 3], axis=1)
        rotation = delta[:, :3, :3]
        angles = np.rad2deg(np.arccos(np.clip((np.trace(rotation, axis1=1, axis2=2)-1)/2, -1, 1)))
        peak("jointOffsetError", offset.max())
        peak("rotationExcessDeg", (angles-LIMIT[1:]).max())
        peak("rotationOrthogonalityError", abs(rotation.transpose(0,2,1)@rotation-np.eye(3)).max())
        h = f.supports[root_shapes[0]]
        com = (np.array(h.a)+h.b)/2
        cm = apply(matrix(h.matrix), np.array(s.shapes[root_shapes[0]].center))
        peak("capsuleCenterResidual", np.linalg.norm(cm-com))
        projection = (com[2]-f.deck[2])*(1 if s.direction.endswith("north") else -1)
        require(int(rows[f.step]["step"]) == f.step, "Mismatched step")
        peak("towProjectionError", abs(projection-float(rows[f.step]["cargo_m"])))
        # Captured root and spine remain one rigid assembly. Each other
        # chain resets to rest in its own captured parent frame.
        root = apply(source, rest)
        s1 = apply(source@skin[7]@bind[7], rest)
        s2 = apply(source@skin[8]@bind[8], rest)
        neutral = root + subtree[:, 7, None]*(s1-root) + subtree[:, 8, None]*(s2-s1)
        actual = apply(source, np.array(f.vertices))
        peak("articulatedBoundExcess", (np.linalg.norm(actual-neutral, axis=1)-reach).max())
        necessary, gap = certify(neutral, com, f.deck, f.half_width, f.half_span, reach)
        blocked.append(necessary.max())
        angular_ids.append(int(necessary.argmax()))
        counts.append([int((necessary > a+1e-6).sum()) for a in ANGLES])
        margins.append(gap.max(axis=1))
        # Measurements of the existing, uncorrected surface.
        area, edges = surface(actual, indices)
        peak("areaRatio", area.sum()/area0.sum())
        peak("maxTriangleAreaGrowthM2", (area-area0).max())
        peak("edgeGrowthM", (edges-edges0).max())
        peak("radiusM", np.linalg.norm(actual-com, axis=1).max())
        for lo, hi in f.rails:
            peak("insideRailVertices", ((actual >= lo) & (actual <= hi)).all(axis=1).sum())
        if previous is not None:
            peak("maxComRelativeStepM", np.linalg.norm(actual-com-previous, axis=1).max())
        previous = actual-com
        for angle in ANGLES:
            peak(f"rigidShiftBound{angle}", 2*metrics["radiusM"]*math.sin(math.radians(angle)/2))
        i = int(gap[-1].argmax())
        if witness is None or gap[-1, i] > witness["margin"]:
            distances = [outside(actual[i], hull) for hull in f.supports]
            near = int(np.argmin(distances))
            witness = dict(step=f.step, vertex=i, margin=float(gap[-1,i]),
                           angularLowerBound=float(necessary[i]), jointReach=float(reach[i]),
                           com=com.tolist(), neutral=neutral[i].tolist(), actual=actual[i].tolist(),
                           deck=f.deck, clearance=float(actual[i,1]-f.deck[1]),
                           nearest=s.names[s.shapes[near].slot], outside=distances[near])
    require(metrics["jointOffsetError"] < .00005 and metrics["rotationExcessDeg"] < .1 and
            metrics["rotationOrthogonalityError"] < .00005 and metrics["towProjectionError"] < .00051 and
            metrics["capsuleCenterResidual"] < .00005 and metrics["articulatedBoundExcess"] <= 0,
            f"Geometry precheck failed {metrics}")
    return dict(direction=s.direction, poses=len(s.frames), metrics=metrics,
                necessaryDeg=max(blocked), necessaryStep=s.frames[int(np.argmax(blocked))].step,
                necessaryVertex=angular_ids[int(np.argmax(blocked))],
                angles=ANGLES, blockedPoses=(np.array(counts)>0).sum(axis=0).tolist(),
                obstructedVertices=np.sum(counts, axis=0).tolist(),
                strongestChordMargin=np.max(margins, axis=0).tolist(), witness=witness)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    files = sorted(parser.parse_args().folder.glob("*/towPose.bin"))
    require(len(files) == 4, "Expected four recordings")
    for file in files:
        print(json.dumps(analyze(file), allow_nan=False), flush=True)
