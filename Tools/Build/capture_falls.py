"""Collect independent crew fall trials from a fresh WildlifePreview package.

Run serially because the players share a local host port. Each invocation checks
for fresh artifacts. A completed capture still requires visual review.
"""
import argparse
import csv
from pathlib import Path
import subprocess
import time

ROOT = Path(__file__).resolve().parents[2]
BUILD = ROOT / "Builds" / "WildlifePreview"
DIRECTIONS = ("right", "left", "forward", "back", "control")
VIEWS = ("side", "quarter")


def check_output(folder, started):
    def fresh(path):
        return path.is_file() and path.stat().st_mtime_ns >= started

    result = folder / "result.txt"
    samples = folder / "samples.csv"
    if not fresh(result) or not fresh(samples):
        raise RuntimeError(f"Missing fresh results in {folder}")
    report = result.read_text(encoding="utf-8-sig")
    if not report.startswith("PASS"):
        raise RuntimeError(report)
    with samples.open(encoding="utf-8-sig", newline="") as source:
        if sum(1 for _ in csv.DictReader(source)) < 2:
            raise RuntimeError("Insufficient samples")
    frames = [p for p in folder.rglob("*")
              if p.suffix.lower() in {".png", ".jpg", ".jpeg"} and fresh(p)]
    if len(frames) < 2:
        raise RuntimeError("Insufficient fresh frames")
    return len(frames)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--direction", choices=DIRECTIONS)
    parser.add_argument("--view", choices=VIEWS)
    args = parser.parse_args()
    exe = BUILD / "ClawCanopyPrototype.exe"
    helper = ROOT / "Assets/Scripts/Prototype/CrewFallCaptureCheck.cs"
    stamp = BUILD / "BUILD_INFO.txt"
    if not helper.exists() or not stamp.exists() or stamp.stat().st_mtime < helper.stat().st_mtime:
        parser.error("Rebuild the preview with CrewFallCaptureCheck first")
    print(stamp.read_text(encoding="utf-8-sig").splitlines()[0], flush=True)
    for direction in ([args.direction] if args.direction else DIRECTIONS):
        for view in ([args.view] if args.view else VIEWS):
            folder = BUILD / "FallChecks" / direction / view
            log = BUILD / f"fall-{direction}-{view}.log"
            started = time.time_ns()
            subprocess.run([str(exe), "-csdev", "-cs-fall-check",
                            "-cs-fall-direction", direction, "-cs-fall-view", view,
                            "-screen-fullscreen", "0", "-screen-width", "1280",
                            "-screen-height", "720", "-logFile", str(log)],
                           cwd=BUILD, check=True, timeout=120)
            count = check_output(folder, started)
            print(direction, view, count, "fresh frames", flush=True)


if __name__ == "__main__":
    main()
