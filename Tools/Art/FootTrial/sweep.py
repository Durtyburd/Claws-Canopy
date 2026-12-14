"""Replay only the locked Blend weights against development foot sweeps."""
import argparse
import contextlib
import csv
import io
import json
import math
import struct
import tempfile
from pathlib import Path

import compare as c

LOCK = {
    "Raptor": "1880b6cf1ca4abe1c5da76b55d13348f3ba5612ac2ad9342cb795c7896f45ba8",
    "Compsognathus": "9f52f7ccaf23d4f4e4432bd9e6aaa7506d880f33e220d12a448cdd3fda46a5db"
}
# Normalized walk, run and leap progress from the original CFT1 headers.
FIT = {"Raptor": (.44129008, .25735831, .48275816),
       "Compsognathus": (.46451598, .81199908, .46511588)}
PHASES = ("Walk", "Run", "Leap", "Landing", "Recovery")


def locked(key):
    length, names, source, mesh = c.load(key)
    stem = c.HERE / "trial-ku6fmc0a" / (key + "-Blend")
    path = stem.with_suffix(".trial")
    raw = path.read_bytes()
    c.check(c.sha(raw) == LOCK[key], "Blend hash mismatch")
    patch = json.loads(stem.with_suffix(".inverse.json").read_text())
    c.check(c.restore(raw, patch) == source.read_bytes(), "Source changed")
    labels = c.region(mesh, length)
    feet = {s: [i for i in labels if labels[i] == s and mesh["positions"][i][1] < .04*length]
            for s in "LR"}
    return names, mesh, c.decode(path), labels, feet


def measure(mesh, labels, feet, local, root, world, support):
    faces = c.compare(mesh, labels, local)
    high, index, *_ = max(faces)
    result = dict(peak=high, face=index, compressed=min(v[2] for v in faces),
                  stretched_faces=sum(v[0] > 3 for v in faces),
                  compressed_faces=sum(v[2] < 1/3 for v in faces),
                  growth_m=max(v[3] for v in faces))
    for side, ids in feet.items():
        points = [c.transform(root, local[i]) for i in ids]
        result[side+"_root_m"] = min(p[1] for p in points)
        result[side+"_gap_m"] = min(c.transform(world, p)[1] for p in points) - support
    result["lowest_m"] = min(result["L_gap_m"], result["R_gap_m"])
    return result


def evaluate(folder, key, rows):
    names, mesh, blend, labels, feet = locked(key)
    for phase in PHASES:
        group = [r for r in rows if r["phase"] == phase]
        c.check(group, "Missing "+key+phase)
        frames = [int(r["frame"]) for r in group]
        c.check(frames == list(range(frames[0], frames[0]+len(group))), "Missing frames")
        if phase in PHASES[:2]:
            times = [float(r["normalized"]) for r in group]
            c.check(times[-1]-times[0] >= .99999 and all(a < b for a, b in zip(times, times[1:])), "Short cycle")
        if phase == "Landing":
            c.check(len(group) == 1 and frames[0] > leap_end, "Invalid landing")
            landing = frames[0]
        if phase == "Leap":
            leap_end = frames[-1]
        if phase == "Recovery":
            c.check(len(group) == 10 and frames[0] == landing+1, "Incomplete recovery")
        for row in group:
            frame = int(row["frame"])
            c.check(row["file"] == f"{key}-{phase}-{frame}.foot", "Wrong filename")
            path = folder / row["file"]
            with path.open("rb") as stream:
                _, number, time, leap = struct.unpack("<4siff", stream.read(16))
            c.check(number == frame and abs(time-float(row["normalized"])) < .00001
                    and abs(leap-float(row["leap"])) < .00001, "Manifest mismatch")
            c.check(0 <= leap <= 1 if phase == "Leap" else leap == -1 and row["grounded"] == "1", "State mismatch")
            world = [float(row[f"m{i}{j}"]) for i in range(3) for j in range(4)]
            support = float(row["support_y"])
            c.check(abs(world[7]-float(row["root_y"])) < .0001 and
                    abs(world[7]-support-float(row["root_above_m"])) < .0001, "Height mismatch")
            unseen = True
            if phase in PHASES[:3]:
                delta = (leap if phase == "Leap" else time) - FIT[key][PHASES.index(phase)]
                unseen = abs(delta if phase == "Leap" else math.remainder(delta, 1)) > .001
            pair = []
            with contextlib.redirect_stdout(io.StringIO()):
                mats, baked, root = c.pose(path, names, len(mesh["positions"]))
                base = c.skin(mesh, mats)
                error = max(math.dist(a, b) for a, b in zip(base, baked))
                c.check(math.isfinite(error) and error < .001, "Bake mismatch "+row["file"])
                for variant, local in (("Original", base), ("Blend", c.skin(blend, mats))):
                    metrics = measure(mesh, labels, feet, local, root, world, support)
                    c.check(all(math.isfinite(v) for v in metrics.values()), "Nonfinite metric")
                    pair.append(dict(**row, variant=variant, unseen=int(unseen), error_m=error, **metrics))
            yield from pair


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path)
    args = parser.parse_args()
    with (args.capture/"sweep.csv").open(encoding="utf-8-sig") as stream:
        rows = list(csv.DictReader(stream))
    c.check({r["species"] for r in rows} == set(LOCK) and all(r["phase"] in PHASES for r in rows), "Unexpected sweep")
    results = []
    for key in LOCK:
        data = list(evaluate(args.capture, key, [r for r in rows if r["species"] == key]))
        results.extend(data)
        print(key, "max bake error", max(r["error_m"] for r in data))
        for phase in PHASES:
            for variant in ("Original", "Blend"):
                batch = [r for r in data if r["phase"] == phase and r["variant"] == variant and r["unseen"]]
                c.check(batch, "No independent samples")
                worst = max(batch, key=lambda r:r["peak"])
                low = [r["lowest_m"] for r in batch]
                print(f"{phase} {variant} n={len(batch)} peak={worst['peak']:.3f} frame={worst['frame']} "
                      f"max faces >3={max(r['stretched_faces'] for r in batch)} <1/3={max(r['compressed_faces'] for r in batch)} "
                      f"lowest foot range={min(low):+.4f}..{max(low):+.4f}m")
    output = Path(tempfile.mkdtemp(dir=c.HERE, prefix="sweep-"))/"comparison.csv"
    with output.open("x", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(results[0]))
        writer.writeheader()
        writer.writerows(results)
    print(output)


if __name__ == "__main__":
    main()
