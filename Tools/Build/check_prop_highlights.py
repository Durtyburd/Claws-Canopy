"""Read-only regression for PrototypeEnvironmentBuildCheck. Requires Pillow.

python -B Tools/Build/check_prop_highlights.py [path/to/EnvironmentChecks]

Exit 1 for <90% white reduction in ANY lit view or new off-channel clipping.
Exit 2 for invalid inputs. REVIEW is advisory for near-white or world drift.
Compare only same-pose 960x540 captures. A pass cannot verify prop presence,
detail, unchanged framing or capture provenance. Inspect the originals too.
"""
import argparse
from pathlib import Path

from PIL import Image, ImageStat

from measure_environment_highlights import DEFAULT, PROP, measure


# Frozen 2026-12-14 05:27 UTC RecoveryPrototype, seconds 09, 15–19.
# Right window (550,315,760,460): pure white, all >=250, any channel 255.
# Then mean RGB inside the beam and away from its core, excluding equipment,
# HUD, moving water and crosshair. Means reduce sensitivity to local motion.
WORLD = ((430, 330, 530, 410), (610, 200, 760, 265))
BASE = {
    # Staged feet -> aim from PrototypeEnvironmentBuildCheck.cs.
    # (34,3.4,148.4) -> (52,1.4,141.8), PreviewDarkness
    "dark-off": (0, 0, 0, (9.0239, 9.078, 10.9008, 5.0127, 5.276, 7.299)),
    "dark-lit": (3446, 3502, 4104, (62.4381, 41.4102, 20.6122, 6.9457, 5.7488, 7.4847)),
    # (-75,-2.72,70) -> (-75,-2.5,68.4), immersed
    "underwater-off": (0, 0, 0, (0, 2, 2.541, 0, 2, 3)),
    "underwater-lit": (5267, 5722, 7991, (56.2281, 48.6574, 35.9984, 5.5849, 5.7519, 4.7003)),
    # (-75,0.1,61) -> (-70,-0.55,65), lit only
    "shore": (3443, 3494, 4110, (137.1993, 130.668, 73.4869, 18.1566, 20.4725, 11.3658)),
    # (0,0.18,17) -> (0,1,32), lit only
    "trail-hud": (3447, 3501, 4117, (59.482, 45.4442, 22.2198, 12.3471, 15.9717, 21.5277)),
}
# Largest absolute channel mean delta 0.0157 across three earlier 960x540
# sets (02:52–53, 03:01, 03:23 UTC). Compare world only across art revisions.
WORLD_DRIFT = 0.016


def sample(path):
    with Image.open(path) as frame:
        if frame.format != "PNG" or frame.size != (960, 540) or frame.mode not in ("RGB", "RGBA"):
            raise ValueError(f"Expected 960x540 RGB(A) PNG: {path}")
        rgb = frame.convert("RGB")
    mask, near, saturated, _ = measure(rgb.crop(PROP))
    means = tuple(round(v, 4) for box in WORLD for v in ImageStat.Stat(rgb.crop(box)).mean)
    return mask.histogram()[255], near, saturated, means


def check(name, sample_values):
    white, near, saturated, means = sample_values
    old, old_near, old_sat, reference = BASE[name]
    off = name.endswith("-off")
    failed = saturated > old_sat if off else white * 10 > old
    drift = [v - ref for v, ref in zip(means, reference)]
    notes = []
    if not off and near >= old_near:
        notes.append("near-white did not decrease")
    if max(map(abs, drift)) > WORLD_DRIFT + 1e-9:
        notes.append("check world lighting, motion and pose")
    reduction = "" if off else f" reduction={1-white/old:.2%}"
    delta = " / ".join(",".join(f"{x:+.4f}" for x in drift[i:i+3]) for i in (0, 3))
    print(f"{name:16} {'FAIL' if failed else 'PASS'} white={white} ({white-old:+}){reduction}"
          f" near={near} ({near-old_near:+}) any={saturated} ({saturated-old_sat:+})"
          f" world RGB deltas={delta}")
    for note in notes:
        print(f"  REVIEW {note}")
    return failed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path, nargs="?", default=DEFAULT)
    folder = parser.parse_args().folder
    try:
        readings = {n: sample(folder / f"environment-{n}.png") for n in BASE}
    except (OSError, ValueError) as error:
        parser.error(str(error))
    for site in ("dark", "underwater"):
        # Both reference poses illuminate the center patch in all three channels.
        lit = readings[site + "-lit"][3][:3]
        off = readings[site + "-off"][3][:3]
        if any(a <= b for a, b in zip(lit, off)):
            parser.error(f"{site}: missing or reversed world beam response, verify lit/off pair")
    failures = sum(check(n, values) for n, values in readings.items())
    print(f"{failures} clipping failures. Verify pose, prop presence and texture detail visually.")
    return int(bool(failures))


if __name__ == "__main__":
    raise SystemExit(main())
