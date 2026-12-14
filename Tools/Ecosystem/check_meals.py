"""Run each staged diet check in a fresh local-only development host."""
from pathlib import Path
import subprocess
import time

ROOT = Path(__file__).resolve().parents[2]
BUILD = ROOT / "Builds" / "CrewPreview"
CASES = ("sated", "reachable", "submerged", "relocated")


def run(arm):
    folder = BUILD / "MealChecks" / arm
    folder.mkdir(exist_ok=True, parents=True)
    result = folder / "result.txt"
    start = time.time_ns()
    # Keep display preferences untouched. Only the process we start can time out.
    proc = subprocess.run([str(BUILD / "ClawCanopyPrototype.exe"),
                           "-csdev", "-cs-wildlife-check", "-cs-meal-check",
                           "-cs-meal-case", arm, "-logFile", str(folder / "player.log")],
                          cwd=BUILD, timeout=105)
    if not result.is_file() or result.stat().st_mtime_ns < start:
        raise RuntimeError(f"{arm} missing fresh output")
    report = result.read_text(encoding="utf-8-sig")
    if proc.returncode or not report.startswith("PASS ") or f"Meal check {arm}" not in report:
        raise RuntimeError(f"{arm} exit {proc.returncode} {report[:500]}")
    print(f"PASS {arm}", flush=True)


if __name__ == "__main__":
    dll = BUILD / "ClawCanopyPrototype_Data" / "Managed" / "Assembly-CSharp.dll"
    if b"WildlifeMealCheck" not in dll.read_bytes():
        raise SystemExit("Rebuild CrewPreview with the meal check first")
    failures = 0
    for arm in CASES:
        try:
            run(arm)
        except (RuntimeError, OSError, subprocess.SubprocessError) as exc:
            print(f"FAIL {exc}", flush=True)
            failures += 1
    raise SystemExit(1 if failures else 0)
