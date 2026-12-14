"""Summarize -csdev -cs-gait-check -cs-eye-sample eyes.csv.

Coordinates are actor-relative world metres (+X right, +Y up, +Z forward).
Head_M is a skull pivot. Eye-named helpers may be inactive or unweighted.
Neither establishes a pupil position, field of view or visible skin.
"""
import argparse
import csv
import math
from collections import defaultdict
from pathlib import Path
from statistics import median

SPECIES = ("Raptor", "Compsognathus", "Pachycephalosaurus", "Iguanodon", "Parasaurolophus", "TRex")
PHASES = ("Idle", "Walk", "Run")
FIELDS = "species,phase,frame,normalized,clip,kind,path,under_head,active,x_m,y_m,z_m".split(",")


def analyze(file):
    reader = csv.DictReader(file)
    if reader.fieldnames != FIELDS:
        raise ValueError("Unexpected eyes.csv header")
    data = defaultdict(dict)
    for row in reader:
        species, phase, kind, path = (row[k] for k in ("species", "phase", "kind", "path"))
        if (species not in SPECIES or phase not in PHASES or kind not in ("head", "eye_candidate")
                or not path or not row["clip"] or row["active"] not in ("0", "1")
                or row["under_head"] not in ("0", "1") or None in row or None in row.values()):
            raise ValueError(f"Bad marker at line {reader.line_num}")
        frame = int(row["frame"])
        nums = tuple(float(row[k]) for k in ("normalized", "x_m", "y_m", "z_m"))
        if not all(map(math.isfinite, nums)):
            raise ValueError(f"Nonfinite sample at line {reader.line_num}")
        markers = data[species, phase].setdefault(frame, {})
        if path in markers:
            raise ValueError(f"Duplicate marker at line {reader.line_num}")
        markers[path] = (kind, row["clip"], nums, row["under_head"], row["active"])

    lines, issues = [], []
    for species in SPECIES:
        expected_paths = None
        for phase in PHASES:
            name = f"{species} {phase}"
            frames = data[species, phase]
            if not frames:
                issues.append(f"missing {name}")
                continue
            positions = defaultdict(list)
            flags = defaultdict(set)
            times = []
            clips = set()
            for frame, markers in sorted(frames.items()):
                heads = [m for m in markers.values() if m[0] == "head"]
                if len(heads) != 1 or heads[0][4] != "1":
                    raise ValueError(f"{name} frame {frame} needs one active head")
                if expected_paths is None:
                    expected_paths = set(markers)
                if set(markers) != expected_paths:
                    raise ValueError(f"{name} frame {frame} changed marker set")
                times.append(heads[0][2][0])
                clips.add(heads[0][1])
                for path, (kind, clip, nums, under, active) in markers.items():
                    if clip != heads[0][1] or nums[0] != times[-1]:
                        raise ValueError(f"Mixed poses in {name} frame {frame}")
                    positions[kind, path].append(nums[1:])
                    flags[path].add((under, active))
            if len(times)<2 or any(b<=a for a,b in zip(times,times[1:])):
                issues.append(f"insufficient advancing samples {name}")
            lines.append(f"{name} frames={len(frames)} normalized={times[0]:.3f}..{times[-1]:.3f} "
                         f"clip={','.join(sorted(clips))} eye_candidates={len(positions)-1}")
            for (kind,path),points in positions.items():
                x,y,z = zip(*points)
                lines.append(f"  {kind} {path} median_xyz_m=({median(x):.4f},{median(y):.4f},{median(z):.4f}) "
                             f"y_m={min(y):.4f}..{max(y):.4f} delta_y_vs_1.2={median(y)-1.2:+.4f} "
                             f"(under_head,active)={sorted(flags[path])}")
    return lines, issues


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path, help="eyes.csv or its gait run folder")
    args = parser.parse_args()
    path = args.capture / "eyes.csv" if args.capture.is_dir() else args.capture
    try:
        with path.open(encoding="utf-8-sig", newline="") as file:
            lines, issues = analyze(file)
    except (ValueError, OSError, csv.Error) as error:
        parser.error(str(error))
    print("\n".join(lines))
    if issues:
        parser.exit(1, "INCOMPLETE " + "; ".join(issues) + "\n")
    print("Complete 18 pose windows. Check gait result.txt separately. Pivots are not optical measurements.")
