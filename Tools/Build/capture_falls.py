"""Collect independent crew fall trials from a fresh WildlifePreview package.

Run serially to avoid competing for rendering time. Each invocation checks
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
    if not report.startswith("PASS") or "reset_verified=True" not in report:
        raise RuntimeError(report)
    with samples.open(encoding="utf-8-sig", newline="") as source:
        rows = list(csv.DictReader(source))
    if len(rows) != 101:
        raise RuntimeError(f"Expected 101 samples, got {len(rows)}")
    for step, row in enumerate(rows):
        filename = f"frame_{step:04d}.jpg"
        if row["filename"] != filename or int(row["physics_step"]) != step:
            raise RuntimeError(f"Frame/physics mismatch at {step}")
        frame = folder / filename
        if not fresh(frame) or not frame.stat().st_size:
            raise RuntimeError(f"Missing, stale or empty frame {filename}")
    return len(rows)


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
                            "-logFile", str(log)],
                           cwd=BUILD, check=True, timeout=120)
            count = check_output(folder, started)
            print(direction, view, count, "fresh frames", flush=True)


if __name__ == "__main__":
    main()
